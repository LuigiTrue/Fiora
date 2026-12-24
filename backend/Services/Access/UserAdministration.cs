using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;

namespace Fiora.Services.Access;

public sealed record UserRow([property: Required] string Id, [property: Required] string Username, [property: Required] string Name,
    [property: Required] string Email, [property: Required] bool Active, [property: Required] bool Admin,
    [property: Required] bool MustChangePassword,
    /// <summary>Todos os estoques e tipos liberados, como Pedidos de compras exige. Administrador sempre tem.</summary>
    [property: Required] bool Complete,
    [property: Required] Feature[] Features, [property: Required] int[] Stocks, [property: Required] int[] Types,
    /// <summary>Volta na gravação: se outra pessoa alterou o usuário no meio, a resposta é 409.</summary>
    [property: Required] string Version);
public sealed record AccessStock([property: Required] int Id, [property: Required] string Code, [property: Required] string Name, [property: Required] bool Active);
public sealed record AccessType([property: Required] int Id, [property: Required] string Name, [property: Required] bool Active);
public sealed record AccessFeature([property: Required] Feature Feature, [property: Required] string Area, [property: Required] string Label,
    [property: Required] string Description, [property: Required] bool Edit, Feature? Requires, [property: Required] bool NeedsComplete);
/// <summary>Usuários e o que pode ser liberado para eles.</summary>
/// <param name="WithoutType">Produtos ativos sem tipo gravado: só administradores os veem.</param>
/// <param name="WithoutStock">Produtos ativos com tipo gravado e sem estoque vinculado: idem.</param>
public sealed record UserDirectory([property: Required] UserRow[] Users, [property: Required] AccessFeature[] Features,
    [property: Required] AccessStock[] Stocks, [property: Required] AccessType[] Types,
    [property: Required] int WithoutType, [property: Required] int WithoutStock);

/// <summary>Usuário novo. O nome de usuário não muda depois: ele assina o histórico.</summary>
public sealed record NewUserInput([Required, StringLength(60)] string Username, [Required, StringLength(255)] string Name,
    [Required, EmailAddress, StringLength(256)] string Email, bool Admin, Feature[]? Features, int[]? Stocks, int[]? Types);
public sealed record UserInput([Required, StringLength(255)] string Name, [Required, EmailAddress, StringLength(256)] string Email, bool Admin,
    Feature[]? Features, int[]? Stocks, int[]? Types, [Required] string Version);
/// <summary>Senha provisória, mostrada uma única vez: não fica guardada em lugar nenhum além do hash.</summary>
public sealed record TemporaryPassword([property: Required] string Id, [property: Required] string Password);

public sealed record AuditRow([property: Required] long Id, [property: Required] DateTimeOffset At, [property: Required] string Actor,
    [property: Required] string Target, [property: Required] AccessAction Action, AuditValues? Before, AuditValues? After);
/// <summary>Valores antes ou depois da mudança. Só vêm os campos que mudaram.</summary>
public sealed record AuditValues(string? Name = null, string? Email = null, bool? Admin = null, bool? Active = null, string[]? Features = null,
    string[]? Stocks = null, string[]? Types = null);
public sealed record AuditPage([property: Required] AuditRow[] Rows, [property: Required] int Total, [property: Required] int Page, [property: Required] int Pages);

/// <summary>Recusa com o código HTTP e o texto que a tela mostra.</summary>
public sealed class UserRefused(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// Cadastro de usuários e permissões, só para administradores. Usuário nunca é excluído. Toda mudança gera uma linha em
/// <see cref="AccessAudit"/> na mesma transação.
/// </summary>
/// <param name="db">O contexto da requisição, o mesmo do <paramref name="users"/>: tudo entra numa transação só.</param>
public sealed class UserAdministration(AppDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole> roles, TimeProvider clock)
{
    private const int PageSize = 25;
    private const string Stale = "Este usuário foi alterado em outra sessão. Recarregue os dados.";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<UserDirectory> ReadAsync(CancellationToken token)
    {
        var people = await db.Users.AsNoTracking().OrderBy(u => u.Name).ThenBy(u => u.UserName).ToListAsync(token);
        var admins = await AdminsAsync(token);
        var features = (await db.UserFeatures.AsNoTracking().ToListAsync(token)).ToLookup(f => f.UserId, f => f.Feature);
        var stocks = (await db.UserLocations.AsNoTracking().ToListAsync(token)).ToLookup(l => l.UserId, l => l.LocationId);
        var types = (await db.UserProductTypes.AsNoTracking().ToListAsync(token)).ToLookup(t => t.UserId, t => t.TypeId);
        var allStocks = (await db.Locations.AsNoTracking().Select(l => new AccessStock(l.Id, l.Code, l.Name, l.IsActive)).ToListAsync(token))
            .OrderBy(l => l.Code.Length).ThenBy(l => l.Code, StringComparer.Ordinal).ToArray();
        var allTypes = await db.Set<CatalogType>().AsNoTracking().OrderBy(t => t.Id).Select(t => new AccessType(t.Id, t.Name, t.Active)).ToArrayAsync(token);
        var active = db.Items.Where(i => i.IsActive);
        var untyped = await active.CountAsync(i => !db.ItemClassifications.Any(c => c.ItemId == i.Id && c.TypeId != null), token);
        var loose = await active.CountAsync(i => db.ItemClassifications.Any(c => c.ItemId == i.Id && c.TypeId != null) &&
            !db.ItemStockLinks.Any(l => l.ItemId == i.Id) && !db.Set<ItemCatalogSettings>().Any(s => s.ItemId == i.Id && s.DefaultLocationId != null), token);
        return new(people.Select(u =>
            {
                var admin = admins.Contains(u.Id);
                var (mine, kinds) = (stocks[u.Id].Order().ToArray(), types[u.Id].Order().ToArray());
                return new UserRow(u.Id, u.UserName ?? "", string.IsNullOrWhiteSpace(u.Name) ? u.UserName ?? "" : u.Name, u.Email ?? "", u.IsActive,
                    admin, u.MustChangePassword,
                    admin || mine.Length > 0 && kinds.Length > 0 && mine.Length == allStocks.Length && kinds.Length == allTypes.Length,
                    features[u.Id].Order().ToArray(), mine, kinds, u.ConcurrencyStamp ?? "");
            }).ToArray(),
            FeatureCatalog.All.Select(f => new AccessFeature(f.Feature, f.Area, f.Label, f.Description, f.Edit, f.Requires, f.NeedsComplete)).ToArray(),
            allStocks, allTypes, untyped, loose);
    }

    /// <summary>Cria o usuário com senha provisória. Sem nada marcado, ele entra e não vê nada.</summary>
    public Task<TemporaryPassword> CreateAsync(NewUserInput input, ApplicationUser actor, CancellationToken token) => InTransaction(async () =>
    {
        var grants = await GrantsAsync(input.Features, input.Stocks, input.Types, token);
        var user = new ApplicationUser
        {
            UserName = input.Username.Trim(), Name = input.Name.Trim(), Email = input.Email.Trim(), EmailConfirmed = true, IsActive = true,
            MustChangePassword = true,
        };
        var password = NewPassword();
        Check(await users.CreateAsync(user, password));
        if (input.Admin) await SetAdminAsync(user, true);
        await WriteGrantsAsync(user.Id, grants, token);
        var after = await ValuesAsync(user, input.Admin, grants, token);
        await RecordAsync(actor, user, AccessAction.Created, null, after, token);
        return new TemporaryPassword(user.Id, password);
    }, token);

    public Task SaveAsync(string id, UserInput input, ApplicationUser actor, CancellationToken token) => InTransaction(async () =>
    {
        var user = await FindAsync(id, token);
        if (user.ConcurrencyStamp != input.Version) throw new UserRefused(409, Stale);
        var wasAdmin = await users.IsInRoleAsync(user, AuthRoles.Admin);
        if (wasAdmin && !input.Admin) await KeepOneAdminAsync(user, token);
        var grants = await GrantsAsync(input.Features, input.Stocks, input.Types, token);
        var before = await ValuesAsync(user, wasAdmin, await ReadGrantsAsync(id, token), token);
        user.Name = input.Name.Trim();
        if (!string.Equals(user.Email, input.Email.Trim(), StringComparison.Ordinal)) Check(await users.SetEmailAsync(user, input.Email.Trim()));
        user.EmailConfirmed = true;
        if (wasAdmin != input.Admin) await SetAdminAsync(user, input.Admin);
        await WriteGrantsAsync(id, grants, token);
        // Também renova a versão quando só as permissões mudaram.
        Check(await users.UpdateAsync(user));
        var after = await ValuesAsync(user, input.Admin, grants, token);
        var (old, now) = Changes(before, after);
        if (old == null && now == null) return true;
        var access = old!.Admin != now!.Admin || old.Features != null || old.Stocks != null || old.Types != null;
        await RecordAsync(actor, user, access ? AccessAction.AccessChanged : AccessAction.Edited, old, now, token);
        return true;
    }, token);

    /// <summary>Desativa ou reativa. Desativado, o usuário perde a sessão na requisição seguinte e continua no histórico.</summary>
    public Task SetActiveAsync(string id, bool active, ApplicationUser actor, CancellationToken token) => InTransaction(async () =>
    {
        var user = await FindAsync(id, token);
        if (user.IsActive == active) return true;
        if (!active && await users.IsInRoleAsync(user, AuthRoles.Admin)) await KeepOneAdminAsync(user, token);
        user.IsActive = active;
        Check(await users.UpdateAsync(user));
        await RecordAsync(actor, user, active ? AccessAction.Reactivated : AccessAction.Deactivated, new(Active: !active), new(Active: active), token);
        return true;
    }, token);

    /// <summary>Senha provisória nova, desbloqueio e troca obrigatória na próxima entrada. As sessões abertas caem.</summary>
    public Task<TemporaryPassword> ResetPasswordAsync(string id, ApplicationUser actor, CancellationToken token) => InTransaction(async () =>
    {
        var user = await FindAsync(id, token);
        var password = NewPassword();
        user.MustChangePassword = true;
        Check(await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password));
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await RecordAsync(actor, user, AccessAction.PasswordReset, null, null, token);
        return new TemporaryPassword(user.Id, password);
    }, token);

    /// <summary>Troca feita pela própria pessoa, com a senha atual. Libera o acesso quando a senha era provisória.</summary>
    public Task ChangeOwnPasswordAsync(ApplicationUser user, string current, string password, CancellationToken token) => InTransaction(async () =>
    {
        if (current == password) throw new UserRefused(400, "A senha nova precisa ser diferente da atual.");
        user.MustChangePassword = false;
        Check(await users.ChangePasswordAsync(user, current, password));
        await RecordAsync(user, user, AccessAction.PasswordChanged, null, null, token);
        return true;
    }, token);

    /// <summary>Mudanças em usuários, da mais recente para a mais antiga.</summary>
    public async Task<AuditPage> AuditAsync(string? userId, int page, CancellationToken token)
    {
        var query = db.AccessAudits.AsNoTracking().Where(a => userId == null || a.TargetId == userId);
        var total = await query.CountAsync(token);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (decimal)PageSize));
        page = Math.Clamp(page, 1, pages);
        var rows = await query.OrderByDescending(a => a.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(token);
        return new(rows.Select(a => new AuditRow(a.Id, a.At, a.Actor, a.Target, a.Action, Parse(a.Before), Parse(a.After))).ToArray(), total, page, pages);
        static AuditValues? Parse(string? json) => json == null ? null : JsonSerializer.Deserialize<AuditValues>(json, Json);
    }

    private sealed record Grants(HashSet<Feature> Features, HashSet<int> Stocks, HashSet<int> Types);

    /// <summary>Confere o que foi marcado. Pedidos de compras sem acesso completo pode ser gravado, mas não vale até completar.</summary>
    private async Task<Grants> GrantsAsync(Feature[]? features, int[]? stocks, int[]? types, CancellationToken token)
    {
        var grants = new Grants([.. features ?? []], [.. stocks ?? []], [.. types ?? []]);
        if (grants.Features.Any(f => !Enum.IsDefined(f))) throw new UserRefused(400, "Funcionalidade desconhecida.");
        if (FeatureCatalog.Broken(grants.Features) is { } broken)
            throw new UserRefused(400, $"{broken.Area}: para liberar \"{broken.Label}\", libere também \"{FeatureCatalog.Of(broken.Requires!.Value).Label}\".");
        if (await db.Locations.CountAsync(l => grants.Stocks.Contains(l.Id), token) != grants.Stocks.Count ||
            await db.Set<CatalogType>().CountAsync(t => grants.Types.Contains(t.Id), token) != grants.Types.Count)
            throw new UserRefused(400, "Um dos estoques ou tipos não existe mais. Recarregue os dados.");
        return grants;
    }

    private async Task<Grants> ReadGrantsAsync(string id, CancellationToken token) => new(
        (await db.UserFeatures.Where(f => f.UserId == id).Select(f => f.Feature).ToListAsync(token)).ToHashSet(),
        (await db.UserLocations.Where(l => l.UserId == id).Select(l => l.LocationId).ToListAsync(token)).ToHashSet(),
        (await db.UserProductTypes.Where(t => t.UserId == id).Select(t => t.TypeId).ToListAsync(token)).ToHashSet());

    private async Task WriteGrantsAsync(string id, Grants grants, CancellationToken token)
    {
        var features = await db.UserFeatures.Where(f => f.UserId == id).ToListAsync(token);
        db.RemoveRange(features.Where(f => !grants.Features.Contains(f.Feature)));
        db.AddRange(grants.Features.Except(features.Select(f => f.Feature)).Select(f => new UserFeature { UserId = id, Feature = f }));
        var stocks = await db.UserLocations.Where(l => l.UserId == id).ToListAsync(token);
        db.RemoveRange(stocks.Where(l => !grants.Stocks.Contains(l.LocationId)));
        db.AddRange(grants.Stocks.Except(stocks.Select(l => l.LocationId)).Select(l => new UserLocation { UserId = id, LocationId = l }));
        var types = await db.UserProductTypes.Where(t => t.UserId == id).ToListAsync(token);
        db.RemoveRange(types.Where(t => !grants.Types.Contains(t.TypeId)));
        db.AddRange(grants.Types.Except(types.Select(t => t.TypeId)).Select(t => new UserProductType { UserId = id, TypeId = t }));
        await db.SaveChangesAsync(token);
    }

    /// <summary>Os nomes entram por extenso: o registro continua legível se um estoque ou tipo for renomeado.</summary>
    private async Task<AuditValues> ValuesAsync(ApplicationUser user, bool admin, Grants grants, CancellationToken token)
    {
        var stocks = await db.Locations.Where(l => grants.Stocks.Contains(l.Id)).Select(l => new { l.Code, l.Name }).ToListAsync(token);
        var types = await db.Set<CatalogType>().Where(t => grants.Types.Contains(t.Id)).Select(t => t.Name).ToListAsync(token);
        return new(user.Name, user.Email, admin, user.IsActive,
            FeatureCatalog.All.Where(f => grants.Features.Contains(f.Feature)).Select(f => $"{f.Area}: {f.Label}").ToArray(),
            stocks.Select(l => l.Name == l.Code ? l.Code : $"{l.Code} · {l.Name}").Order(StringComparer.Ordinal).ToArray(),
            types.Order(StringComparer.Ordinal).ToArray());
    }

    private static (AuditValues? Before, AuditValues? After) Changes(AuditValues before, AuditValues after)
    {
        var name = before.Name != after.Name;
        var email = before.Email != after.Email;
        var admin = before.Admin != after.Admin;
        var features = !before.Features!.SequenceEqual(after.Features!);
        var stocks = !before.Stocks!.SequenceEqual(after.Stocks!);
        var types = !before.Types!.SequenceEqual(after.Types!);
        if (!(name || email || admin || features || stocks || types)) return (null, null);
        return (Pick(before), Pick(after));
        AuditValues Pick(AuditValues v) => new(name ? v.Name : null, email ? v.Email : null, admin ? v.Admin : null, null,
            features ? v.Features : null, stocks ? v.Stocks : null, types ? v.Types : null);
    }

    private async Task RecordAsync(ApplicationUser actor, ApplicationUser target, AccessAction action, AuditValues? before, AuditValues? after,
        CancellationToken token)
    {
        db.AccessAudits.Add(new()
        {
            At = clock.GetUtcNow(), ActorId = actor.Id, Actor = actor.UserName ?? "", TargetId = target.Id, Target = target.UserName ?? "", Action = action,
            Before = before == null ? null : JsonSerializer.Serialize(before, Json), After = after == null ? null : JsonSerializer.Serialize(after, Json),
        });
        await db.SaveChangesAsync(token);
    }

    private async Task<HashSet<string>> AdminsAsync(CancellationToken token) =>
        (await (from m in db.UserRoles join r in db.Roles on m.RoleId equals r.Id where r.Name == AuthRoles.Admin select m.UserId).ToListAsync(token)).ToHashSet();

    /// <summary>Chamado com a trava da transação: duas pessoas não conseguem rebaixar uma à outra ao mesmo tempo.</summary>
    private async Task KeepOneAdminAsync(ApplicationUser leaving, CancellationToken token)
    {
        if (!leaving.IsActive) return;
        var admins = await AdminsAsync(token);
        if (!await db.Users.AnyAsync(u => u.IsActive && u.Id != leaving.Id && admins.Contains(u.Id), token))
            throw new UserRefused(409, "Este é o único administrador ativo. Torne outra pessoa administradora antes.");
    }

    private async Task SetAdminAsync(ApplicationUser user, bool admin)
    {
        if (admin && !await roles.RoleExistsAsync(AuthRoles.Admin)) Check(await roles.CreateAsync(new(AuthRoles.Admin)));
        Check(admin ? await users.AddToRoleAsync(user, AuthRoles.Admin) : await users.RemoveFromRoleAsync(user, AuthRoles.Admin));
    }

    private async Task<ApplicationUser> FindAsync(string id, CancellationToken token)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, token) ?? throw new UserRefused(404, "Usuário não encontrado.");
        // O administrador que altera o próprio usuário já tem o registro carregado desde o início da requisição.
        await db.Entry(user).ReloadAsync(token);
        return user;
    }

    private async Task<T> InTransaction<T>(Func<Task<T>> work, CancellationToken token)
    {
        if (!db.Database.IsRelational()) return await work();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997446)", token);
        var result = await work();
        await tx.CommitAsync(token);
        return result;
    }

    private static void Check(IdentityResult result)
    {
        if (result.Succeeded) return;
        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))) throw new UserRefused(409, Stale);
        throw new UserRefused(400, string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    /// <summary>Três blocos de quatro, sem caracteres que se confundem, cada um com maiúscula, minúscula e número.</summary>
    private static string NewPassword()
    {
        const string upper = "ABCDEFGHJKMNPQRSTUVWXYZ", lower = "abcdefghjkmnpqrstuvwxyz", digits = "23456789";
        return string.Join('-', Enumerable.Range(0, 3).Select(_ =>
        {
            char[] block = [Pick(upper), Pick(lower), Pick(digits), Pick(upper + lower + digits)];
            RandomNumberGenerator.Shuffle(block.AsSpan());
            return new string(block);
        }));
        static char Pick(string from) => from[RandomNumberGenerator.GetInt32(from.Length)];
    }
}
