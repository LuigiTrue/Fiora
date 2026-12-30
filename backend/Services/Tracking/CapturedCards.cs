using System.Security.Cryptography;
using System.Text.Json;
using Fiora.Infrastructure.Json;
using Fiora.Models;

namespace Fiora.Services.Tracking;

/// <summary>
/// Chave da NF de cada cartão criado ou escolhido na Captura, lida da reserva guardada no cofre. Serve à nota aberta por um PDF sem todos
/// os dados: ela não tem ficha no banco, mas o cartão recebe os anexos e é identificado do mesmo jeito.
/// </summary>
public static class CapturedCards
{
    private sealed record Reserved(TrelloCardLink? Card = null, bool Rejected = false, string? Key = null);

    public static Dictionary<string, string> Keys(SigningStore store, bool sandbox)
    {
        var keys = new Dictionary<string, string>();
        try
        {
            foreach (var file in store.CardReservations(sandbox))
                // Uma reserva ilegível não esconde as demais.
                try
                {
                    if (store.Read<Reserved>(file) is { Rejected: false, Card.Id: { } card, Key: { Length: 44 } key } && file == "card-" + SigningStore.Id(key, sandbox))
                        keys[card] = key;
                }
                catch (Exception e) when (e is IOException or CryptographicException or JsonException) { }
        }
        // Sem cofre configurado, não há cartão da Captura.
        catch (SigningException) { }
        return keys;
    }
}
