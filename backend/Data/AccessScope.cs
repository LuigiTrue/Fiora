using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Fiora.Domain.Entities;

namespace Fiora.Data;

/// <summary>
/// O que uma requisição pode ver e fazer. Estoques e tipos dizem o que aparece; funcionalidades, o que pode ser feito. Um produto
/// é permitido quando o tipo gravado está liberado e ele está vinculado a um estoque liberado. Ver docs/acesso.md.
/// </summary>
public sealed class AccessScope
{
    /// <summary>Sem restrição: importações, rotinas em segundo plano, migrations e administradores.</summary>
    public static readonly AccessScope System = new() { All = true, Complete = true };
    /// <summary>Nada liberado: requisição sem sessão, ou com sessão que ainda precisa trocar a senha.</summary>
    public static readonly AccessScope Denied = new();

    public bool All { get; init; }
    /// <summary>Todos os estoques e todos os tipos cadastrados estão liberados. Exigido por Pedidos de compras.</summary>
    public bool Complete { get; init; }
    public IReadOnlySet<Feature> Features { get; init; } = new HashSet<Feature>();
    public int[] Locations { get; init; } = [];
    public string[] LocationCodes { get; init; } = [];
    public int[] Types { get; init; } = [];
    public int[] Items { get; init; } = [];
    public string[] ItemCodes { get; init; } = [];
    /// <summary>Códigos sem os zeros à esquerda: as SCs e cotações do Soul MV nem sempre os trazem.</summary>
    public string[] ItemKeys { get; init; } = [];
    /// <summary>
    /// Produtos permitidos que também estão em estoque não liberado. Neles o saldo mostrado é só parte do total, então cobertura,
    /// ruptura e sugestão de compra ficam indisponíveis.
    /// </summary>
    public IReadOnlySet<int> Shared { get; init; } = new HashSet<int>();
    /// <summary>Os mesmos produtos de <see cref="Shared"/>, pelo código.</summary>
    public IReadOnlySet<string> SharedCodes { get; init; } = new HashSet<string>();

    private string? signature;
    /// <summary>
    /// Identifica o que está visível, para um cálculo guardado em memória nunca servir a quem vê outra coisa. Quem tem o mesmo
    /// acesso divide o mesmo cálculo; mudou o acesso, muda a chave.
    /// </summary>
    public string Signature => signature ??= All ? "tudo" : Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<int>(
        [Items.Length, .. Items.Order(), Locations.Length, .. Locations.Order(), .. Types.Order(), .. Shared.Order()])));

    public bool Allows(Feature feature) => FeatureCatalog.Allows(this, feature);
    public bool AllowsItem(int id) => All || Items.Contains(id);
    public bool AllowsLocation(int id) => All || Locations.Contains(id);
    public bool AllowsStock(string code) => All || LocationCodes.Contains(code);
    public bool AllowsType(int id) => All || Types.Contains(id);
}

/// <summary>
/// Escopo em vigor, lido pelo <see cref="AppDbContext"/> quando ele é criado. Dentro de uma requisição vale o do usuário; fora
/// dela (rotinas, migrations, testes de serviço), o do sistema.
/// </summary>
public static class AccessContext
{
    private sealed class Holder(AccessScope scope)
    {
        public AccessScope Scope { get; set; } = scope;
    }

    private static readonly AsyncLocal<Holder?> Ambient = new();

    public static AccessScope Current => Ambient.Value?.Scope ?? AccessScope.System;

    /// <summary>Vale até o descarte, para tudo o que for chamado a partir daqui.</summary>
    public static IDisposable Enter(AccessScope scope)
    {
        var previous = Ambient.Value;
        Ambient.Value = new Holder(scope);
        return new Restore(previous);
    }

    /// <summary>
    /// Tira o filtro do que for chamado até o descarte. Use só em gravação que vale para o hospital inteiro (importações) ou depois
    /// de conferir o acesso, e filtre o que voltar para a tela.
    /// </summary>
    public static IDisposable Unfiltered() => Enter(AccessScope.System);

    /// <summary>
    /// Troca o escopo da requisição em andamento. O valor de um <see cref="AsyncLocal{T}"/> não volta para quem chamou; o objeto
    /// criado no início da requisição é o mesmo em todos os passos, então a troca vale para o que vem depois.
    /// </summary>
    internal static void Replace(AccessScope scope) =>
        (Ambient.Value ?? throw new InvalidOperationException("Não há requisição em andamento.")).Scope = scope;

    private sealed class Restore(Holder? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }
}

/// <summary>Gravação de produto, estoque ou tipo fora do acesso. A API responde 404, como na leitura.</summary>
public sealed class OutOfScopeException() : Exception("Registro fora do acesso do usuário.");
