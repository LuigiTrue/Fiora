using Fiora.Models.Analytics;
using Fiora.Services.Import.Interfaces;

namespace Fiora.Services.Import;

public enum ReportKind { Consumo, Financeiro, Entradas }

public sealed record ReportRegistration(ReportKind Kind, DateOnly Month, DateOnly Through, DateTimeOffset RegisteredAt,
    string FileName, Guid Id, ConsumptionOperationStatus Status, int? EntryCount);

public static class ReportCalendar
{
    public static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Brasilia).DateTime);

    public static int FirstYear(DateOnly today, IEnumerable<ReportRegistration> history) =>
        history.Select(r => r.Month.Year).Append(today.Year - 1).Min();

    public static bool IsCurrent(ReportRegistration registration, DateOnly today)
    {
        var month = registration.Month;
        var end = month.Year == today.Year && month.Month == today.Month ? today : month.AddMonths(1).AddDays(-1);
        return registration.Status == ConsumptionOperationStatus.Completed &&
            (registration.Kind != ReportKind.Consumo || registration.Through >= end);
    }
}

public sealed class MonthlyReports(IConsumptionImportService consumption, IMonthlyPriceImportService prices,
    IStockEntryImportService entries)
{
    public IMonthlyReportImportService For(ReportKind kind) => kind switch
    {
        ReportKind.Consumo => consumption,
        ReportKind.Financeiro => prices,
        ReportKind.Entradas => entries,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public async Task<List<ReportRegistration>> HistoryAsync(CancellationToken token)
    {
        var history = new List<ReportRegistration>();
        foreach (var kind in Enum.GetValues<ReportKind>())
        {
            var results = await For(kind).GetImportsAsync(token);
            history.AddRange(results.Select(r => new ReportRegistration(kind, r.ConsumptionPeriod!.StartDate,
                r.ConsumptionPeriod.EndDate, TimeZoneInfo.ConvertTime(r.CompletedAt!.Value, ReportCalendar.Brasilia),
                r.SourceFileName, r.ImportId, r.Status, r.EntryCount)));
        }
        return history.OrderByDescending(r => r.RegisteredAt).ThenBy(r => r.Id).ToList();
    }
}
