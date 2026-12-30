using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Fiora.Models;

namespace Fiora.Infrastructure.Json;

/// <param name="Discarded">Envios anteriores que a pessoa desconsiderou para enviar outra versão. Servem de histórico.</param>
public sealed record SigningEntry(string Key, string Digest, string Owner, StampRegion[] Regions, SigningReceipt Receipt,
    Dictionary<string, SignaturePosition[]>? Positions = null, SigningReceipt[]? Discarded = null);

// Uma reserva durável precede a chamada externa. Um processo interrompido deixa o envio em conferência.
public sealed class SigningStore(IConfiguration config, IDataProtectionProvider protection, IWebHostEnvironment environment)
{
    private readonly IDataProtector protector = protection.CreateProtector("Fiora.Autentique.v1");
    private string Root
    {
        get
        {
            var path = config["Autentique:StoragePath"];
            if (string.IsNullOrWhiteSpace(path) && environment.IsDevelopment())
                path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fiora", "Autentique");
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                Path.GetFullPath(path).StartsWith(Path.Combine(environment.ContentRootPath, "wwwroot"), StringComparison.OrdinalIgnoreCase))
                throw new SigningException(503, "Configure uma pasta privada e persistente para o registro do Autentique.");
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
            else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return path;
        }
    }

    public static string Id(string key, bool sandbox) => (sandbox ? "test-" : "live-") +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public IEnumerable<string> CardReservations(bool sandbox) => Files("card-", sandbox);

    /// <summary>Registros de um tipo no ambiente informado, como <c>card-</c> e <c>opme-</c>.</summary>
    public IEnumerable<string> Files(string prefix, bool sandbox) =>
        Directory.EnumerateFiles(Root, prefix + (sandbox ? "test-*.bin" : "live-*.bin"))
            .Select(path => Path.GetFileNameWithoutExtension(path));

    public T? Read<T>(string id) where T : class
    {
        try
        {
            var encrypted = File.ReadAllBytes(Path.Combine(Root, id + ".bin"));
            return JsonSerializer.Deserialize<T>(protector.Unprotect(encrypted)) ?? throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return null; }
    }

    public IDisposable Lock(string id)
    {
        var file = Path.Combine(Root, id + ".lock");
        try { return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new SigningException(409, "Já existe uma operação em andamento. Aguarde e confira o envio."); }
    }

    public void Delete(string id) => File.Delete(Path.Combine(Root, id + ".bin"));

    public void Write<T>(string id, T item)
    {
        var file = Path.Combine(Root, id + ".bin");
        var temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(protector.Protect(JsonSerializer.SerializeToUtf8Bytes(item)));
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
