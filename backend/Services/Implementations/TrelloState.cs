using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

internal sealed record TrelloModel(string Id, string Name);

// Uma credencial de serviço por processo, fixa até reiniciar o backend.
public sealed class TrelloOptions
{
    public string ApiKey { get; set; } = "";
    public string ApiToken { get; set; } = "";
    public string BoardId { get; set; } = "";
}

public sealed class TrelloState(TimeProvider clock)
{
    internal readonly TrelloCache<TrelloMember> Account = new(clock);
    internal readonly TrelloCache<TrelloBoard[]> Boards = new(clock);
    internal readonly TrelloCache<TrelloStructure> Structure = new(clock);
    internal readonly TrelloCache<TrelloConnection> Connection = new(clock);
    // Modelos ocultos do quadro: a busca passa por todos os cartões arquivados.
    internal readonly TrelloCache<TrelloModel[]> Hidden = new(clock);
    private readonly Queue<DateTimeOffset> requests = new();
    private readonly Queue<DateTimeOffset> members = new();
    private DateTimeOffset pausedUntil;

    internal void Reserve(bool memberRequest)
    {
        lock (requests)
        {
            var now = clock.GetUtcNow();
            while (requests.TryPeek(out var start) && start <= now.AddSeconds(-10)) requests.Dequeue();
            while (members.TryPeek(out var first) && first <= now.AddMinutes(-15)) members.Dequeue();
            if (now < pausedUntil) throw Wait(pausedUntil - now);
            // O teto por token (100) também mantém a chave abaixo de 300 em 10 s.
            if (requests.Count >= 100) throw Wait(requests.Peek().AddSeconds(10) - now);
            if (memberRequest && members.Count >= 100) throw Wait(members.Peek().AddMinutes(15) - now);
            requests.Enqueue(now);
            if (memberRequest) members.Enqueue(now);
        }
    }

    internal TrelloException Pause(TimeSpan? delay)
    {
        lock (requests)
        {
            var now = clock.GetUtcNow();
            var until = now + (delay is { TotalSeconds: > 0 and <= 86400 } d ? d : TimeSpan.FromSeconds(10));
            if (until > pausedUntil) pausedUntil = until;
            return Wait(pausedUntil - now);
        }
    }

    private static TrelloException Wait(TimeSpan delay)
    {
        var seconds = (int)Math.Ceiling(delay.TotalSeconds);
        return new(429, $"Limite de consultas ao Trello atingido. Tente novamente em {seconds} s.", seconds);
    }
}

// Apenas cinco entradas estruturais. Agrupa leituras concorrentes e permite
// retestar sem disparar uma nova consulta a cada clique.
internal sealed class TrelloCache<T>(TimeProvider clock) where T : class
{
    private sealed record Entry(T Value, DateTimeOffset At);
    private volatile Entry? entry;
    private readonly SemaphoreSlim gate = new(1, 1);

    public T? Read(bool refresh = false) => entry is { } e &&
        clock.GetUtcNow() - e.At < TimeSpan.FromSeconds(refresh ? 5 : 300) ? e.Value : null;

    public async Task<T> GetAsync(Func<Task<T>> load, CancellationToken token, bool refresh = false)
    {
        await gate.WaitAsync(token);
        try
        {
            if (Read(refresh) is { } value) return value;
            entry = null;
            var result = await load();
            entry = new(result, clock.GetUtcNow());
            return result;
        }
        finally { gate.Release(); }
    }
}
