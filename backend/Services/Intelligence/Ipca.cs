using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Services.Import;

namespace Fiora.Services.Intelligence;

/// <summary>Variações mensais guardadas. Corrige um preço de um mês para outro sem consultar a API.</summary>
public sealed class IpcaSeries(IReadOnlyDictionary<DateOnly, decimal> variations)
{
    public DateOnly? Through { get; } = variations.Count == 0 ? null : variations.Keys.Max();

    /// <summary>
    /// Fator do mês da compra antiga até o mês da compra atual: acumula as variações dos meses seguintes ao da compra antiga,
    /// até o da atual. O IPCA sai no mês seguinte, então os meses ainda não publicados ficam sem correção. Nulo quando não há
    /// índice guardado ou falta um mês no meio.
    /// </summary>
    public decimal? Factor(DateOnly from, DateOnly to)
    {
        if (Through is not DateOnly last) return null;
        var factor = 1m;
        for (var month = Month(from).AddMonths(1); month <= Month(to) && month <= last; month = month.AddMonths(1))
        {
            if (!variations.TryGetValue(month, out var variation)) return null;
            factor *= 1 + variation / 100;
        }
        return factor;
    }

    private static DateOnly Month(DateOnly day) => new(day.Year, day.Month, 1);
}

/// <summary>
/// Lê a série 433 (IPCA, variação mensal) do Banco Central e guarda em <c>ipca_indexes</c>. A consulta é pública e não leva
/// nenhum dado do hospital. Se a API falhar, as telas seguem com o último índice guardado.
/// </summary>
public sealed class IpcaService(HttpClient http, IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private const int HistoryMonths = 36;

    private sealed record Point([property: JsonPropertyName("data")] string Date, [property: JsonPropertyName("valor")] string Value);

    public static async Task<IpcaSeries> ReadAsync(AppDbContext db, CancellationToken token) =>
        new(await db.Set<IpcaIndex>().AsNoTracking().ToDictionaryAsync(i => i.Month, i => i.Variation, token));

    /// <summary>Busca os meses que faltam. Com o mês anterior já guardado, não chama a API.</summary>
    public async Task<int> RefreshAsync(CancellationToken token)
    {
        var today = ReportCalendar.Today(clock);
        var current = new DateOnly(today.Year, today.Month, 1);
        await using var db = await factory.CreateDbContextAsync(token);
        var last = await db.Set<IpcaIndex>().MaxAsync(i => (DateOnly?)i.Month, token);
        if (last >= current.AddMonths(-1)) return 0;
        // Relê os dois últimos meses guardados, para uma revisão do IBGE entrar também.
        var from = last?.AddMonths(-2) ?? current.AddMonths(-HistoryMonths);
        static string Day(DateOnly day) => Uri.EscapeDataString(day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        using var response = await http.GetAsync($"dados/serie/bcdata.sgs.433/dados?formato=json&dataInicial={Day(from)}&dataFinal={Day(current)}", token);
        response.EnsureSuccessStatusCode();
        var points = await response.Content.ReadFromJsonAsync<Point[]>(token) ?? [];
        var stored = await db.Set<IpcaIndex>().Where(i => i.Month >= from).ToDictionaryAsync(i => i.Month, token);
        var saved = 0;
        foreach (var point in points)
        {
            if (!DateOnly.TryParseExact(point.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) || month.Day != 1 || month > current ||
                !decimal.TryParse(point.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var variation) || variation is <= -100 or >= 1000) continue;
            if (!stored.TryGetValue(month, out var row)) db.Add(stored[month] = row = new IpcaIndex { Month = month });
            else if (row.Variation == variation) continue;
            (row.Variation, row.FetchedAt) = (variation, clock.GetUtcNow());
            saved++;
        }
        await db.SaveChangesAsync(token);
        return saved;
    }
}

/// <summary>Confere o IPCA ao iniciar e a cada <c>Ipca:RefreshHours</c> (12 horas; 0 desliga).</summary>
public sealed class IpcaWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<IpcaWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = Math.Clamp(config.GetValue("Ipca:RefreshHours", 12), 0, 168);
        if (hours == 0) return;
        try { await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromHours(hours));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IpcaService>().RefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested && ex is not OutOfMemoryException)
            { log.LogWarning("IPCA não atualizado ({Reason}). As telas usam o último índice guardado.", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
