using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Documents;

namespace Fiora.Services.Opme;

/// <summary>Documento do processo na pasta e no cartão. <c>Current</c> é o nome da versão mais recente, assinada ou não.</summary>
public sealed record OpmeFile(string Kind, string Name, string? Current = null, string? AttachmentId = null, string? Attached = null,
    int Signed = 0, int Signers = 0)
{
    public string Latest => Current ?? Name;
    public bool OnCard => AttachmentId != null && Attached == Latest;
    public bool Complete => OnCard && Signers > 0 && Signed >= Signers;
}

public sealed record OpmeCard(string BoardId, string BoardName, string? Marker, CardTask[] Tasks, TrelloCardLink? Link = null, bool Rejected = false);

public sealed record OpmeRecord(string Key, bool Sandbox, string Owner, int Year, int Month, string Folder, string Patient, DateOnly? Surgery,
    string Supplier, DateOnly? Issued, decimal? Total, DateOnly? Due, string? Payment, SupportingBox? EntryBox, OpmeFile[] Files,
    OpmeCard? Card, DateTimeOffset Created, DateTimeOffset Updated);

/// <summary>Nome curto e dados para pagamento de um fornecedor de OPME, guardados para as próximas notas.</summary>
public sealed record OpmeSupplier([property: Required] string Cnpj, [property: Required] string Name, string? Payment);

/// <summary>
/// Andamento dos processos do OPME. Traz nome de paciente, então fica no mesmo cofre criptografado dos recibos de assinatura,
/// fora do banco e do repositório. Os documentos continuam só na pasta do usuário e no cartão.
/// </summary>
public sealed class OpmeStore(SigningStore store, IConfiguration config)
{
    private const string Prefix = "opme-", Suppliers = "opme-fornecedores";
    public bool Sandbox => config.GetValue("Autentique:Sandbox", true);
    private string Id(string key) => Prefix + SigningStore.Id(key, Sandbox);

    public IDisposable Lock(string key) => store.Lock(Id(key));
    public OpmeRecord? Read(string key) => store.Read<OpmeRecord>(Id(key));
    public void Write(OpmeRecord record) => store.Write(Id(record.Key), record);
    public void Delete(string key) => store.Delete(Id(key));

    public OpmeRecord[] All()
    {
        // Um registro ilegível (chaves trocadas, arquivo cortado) não esconde os demais. Abri-lo pela chave mostra o erro.
        OpmeRecord? Try(string file)
        {
            try { return store.Read<OpmeRecord>(file); }
            catch (Exception e) when (e is IOException or CryptographicException or JsonException) { return null; }
        }
        return store.Files(Prefix, Sandbox).Select(Try).OfType<OpmeRecord>().ToArray();
    }

    /// <summary>Cartões do OPME, que a sincronização da Captura não deve tocar. Sem cofre configurado, não há nenhum.</summary>
    public HashSet<string> CardIds()
    {
        try { return All().Select(r => r.Card?.Link?.Id).OfType<string>().ToHashSet(); }
        catch (SigningException) { return []; }
    }

    /// <summary>Recibo do Autentique da NF (<c>kind</c> nulo) ou de um documento de apoio, sem conferir a conta que enviou.</summary>
    public SigningEntry? Receipt(string key, string? kind = null) =>
        store.Read<SigningEntry>((kind == null ? "" : kind + "-") + SigningStore.Id(key, Sandbox)) is { Receipt.Status: not "rejected" } entry ? entry : null;

    public T? Reservation<T>(string key) where T : class => store.Read<T>("card-" + SigningStore.Id(key, Sandbox));

    public OpmeSupplier[] SupplierList() => store.Read<OpmeSupplier[]>(Suppliers) ?? [];
    public void Save(OpmeSupplier supplier)
    {
        using var guard = store.Lock(Suppliers);
        store.Write(Suppliers, SupplierList().Where(s => s.Cnpj != supplier.Cnpj).Append(supplier).OrderBy(s => s.Name).ToArray());
    }
}
