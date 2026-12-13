using System.Security.Cryptography;
using System.Text;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

// Compartilhado por todos os usuários do processo. Guarda apenas hashes e prazos.
public sealed class PortalDanfeLimit(TimeProvider clock)
{
    private readonly Queue<DateTimeOffset> requests = new();
    private readonly Dictionary<string, DateTimeOffset> cooldowns = new();

    public void Reserve(string key)
    {
        lock (requests)
        {
            var now = clock.GetUtcNow();
            while (requests.TryPeek(out var first) && first <= now.AddMinutes(-1)) requests.Dequeue();
            foreach (var pair in cooldowns)
                if (pair.Value <= now) cooldowns.Remove(pair.Key);

            Check("global", now, "Limite do Portal Danfe atingido.");
            Check(Hash(key[6..20]), now, "Cota do emitente esgotada.");
            var digest = Hash(key);
            Check(digest, now, "Esta chave já foi consultada recentemente.");
            if (requests.Count >= 60) throw Wait(requests.Peek().AddMinutes(1) - now, "Limite de 60 consultas por minuto.");
            requests.Enqueue(now);
            cooldowns[digest] = now.AddSeconds(30);
        }
    }

    public CaptureException Pause(string key, string? code, TimeSpan? retry)
    {
        var supplier = code == "cota_cnpj";
        var daily = supplier || code == "cota_404_ip";
        var delay = retry is { TotalSeconds: > 0 and <= 86400 } value ? value : TimeSpan.FromMinutes(1);
        var id = supplier ? Hash(key[6..20]) : "global";
        lock (requests)
        {
            var until = clock.GetUtcNow() + delay;
            if (until > cooldowns.GetValueOrDefault(id)) cooldowns[id] = until;
        }
        return Wait(delay, supplier ? "Cota diária do emitente esgotada." :
            daily ? "Cota diária de notas não encontradas esgotada." : "Limite de consultas do Portal Danfe atingido.");
    }

    private void Check(string id, DateTimeOffset now, string message)
    {
        if (cooldowns.TryGetValue(id, out var until)) throw Wait(until - now, message);
    }

    private static CaptureException Wait(TimeSpan delay, string message)
    {
        int seconds = (int)Math.Ceiling(delay.TotalSeconds);
        return new(429, $"{message} Aguarde {seconds} s antes de tentar novamente.", seconds);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));
}
