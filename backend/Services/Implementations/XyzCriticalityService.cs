using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models.Analytics;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public class XyzCriticalityService(IDbContextFactory<AppDbContext> factory, IHttpContextAccessor http,
    TimeProvider clock) : IXyzCriticalityService
{
    public async Task<ItemCriticalityDto?> GetItemCriticalityAsync(int itemId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await Rows(db.Items.Where(i => i.Id == itemId)).SingleOrDefaultAsync(cancellationToken);
    }

    public Task<PagedResultDto<ItemCriticalityDto>> GetItemsAsync(ItemFilterDto filter, PageRequestDto pagination,
        CancellationToken cancellationToken = default) => ListAsync(filter, pagination, false, null, cancellationToken);

    public Task<PagedResultDto<ItemCriticalityDto>> GetItemsByCriticalityAsync(XyzCriticality criticality, ItemFilterDto filter,
        PageRequestDto pagination, CancellationToken cancellationToken = default) => ListAsync(filter, pagination, true, criticality, cancellationToken);

    public Task<PagedResultDto<ItemCriticalityDto>> GetUnclassifiedItemsAsync(ItemFilterDto filter, PageRequestDto pagination,
        CancellationToken cancellationToken = default) => ListAsync(filter, pagination, true, null, cancellationToken);

    private async Task<PagedResultDto<ItemCriticalityDto>> ListAsync(ItemFilterDto filter, PageRequestDto pagination,
        bool filterByClass, XyzCriticality? criticality, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var rows = Rows(Items(db, filter));
        if (filterByClass) rows = rows.Where(r => r.Criticality == criticality);
        return await PageAsync(rows.OrderBy(r => r.Item.Name).ThenBy(r => r.Item.ItemId), pagination, token);
    }

    public async Task<CriticalityDistributionDto> GetCriticalityDistributionAsync(ItemFilterDto filter, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var counts = await Rows(Items(db, filter)).GroupBy(r => r.Criticality)
            .Select(g => new { Class = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        int Count(XyzCriticality? level) => counts.FirstOrDefault(c => c.Class == level)?.Count ?? 0;
        return new() { XCount = Count(XyzCriticality.X), YCount = Count(XyzCriticality.Y),
            ZCount = Count(XyzCriticality.Z), UnclassifiedCount = Count(null) };
    }

    public async Task<ItemCriticalityDto> UpdateItemCriticalityAsync(int itemId, UpdateItemCriticalityDto request,
        CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var principal = http.HttpContext?.User ?? new ClaimsPrincipal();
        var userId = principal.Identity?.IsAuthenticated == true ? principal.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        return await ApplyAsync(db, itemId, request, userId, clock, cancellationToken);
    }

    /// <summary>Confere e grava a criticidade no contexto de quem chama; o cadastro do produto faz isso junto com o resto.</summary>
    public static async Task<ItemCriticalityDto> ApplyAsync(AppDbContext db, int itemId, UpdateItemCriticalityDto request, string? userId,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        // A decisão é clínica e guarda autor: além da rota, confere no banco quem está gravando.
        var admins = from membership in db.UserRoles
                     join role in db.Roles on membership.RoleId equals role.Id
                     where role.Name == AuthRoles.Admin
                     select membership.UserId;
        if (userId is null || !await db.Users.AnyAsync(u => u.Id == userId && u.IsActive && (admins.Contains(u.Id) ||
                db.UserFeatures.Any(f => f.UserId == u.Id && f.Feature == Feature.CriticalityEdit)), cancellationToken))
            throw new UnauthorizedAccessException("Você não tem permissão para definir a criticidade.");

        if (request.Criticality is { } level && !Enum.IsDefined(level))
            throw new ArgumentException("Escolha uma classe XYZ válida.");
        var reason = request.Reason?.Trim();
        if (reason?.Length > 500) throw new ArgumentException("A justificativa pode ter até 500 caracteres.");
        var row = await Rows(db.Items.Where(i => i.Id == itemId && i.IsActive)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("O produto não está disponível no catálogo ativo.");
        var master = await db.ItemFamilyLinks.IgnoreQueryFilters().Where(l => l.ItemId == itemId && l.Status == FamilyLinkStatus.Confirmed)
            .Select(l => l.MasterItemId).FirstOrDefaultAsync(cancellationToken);
        if (master != 0)
        {
            var name = await db.Items.Where(i => i.Id == master).Select(i => i.Code + " · " + i.Name).SingleOrDefaultAsync(cancellationToken);
            throw new ArgumentException(name == null ? "Esse produto faz parte de uma família cujo mestre está fora do seu acesso."
                : $"Esse produto faz parte da família de {name}. Defina a criticidade no mestre.");
        }
        if (row.Criticality == request.Criticality) return row;
        if (request.ExpectedVersion is int expected && expected != row.Version) throw new DbUpdateConcurrencyException();

        db.ItemCriticalityChanges.Add(new() { ItemId = itemId, Version = row.Version + 1, PreviousCriticality = row.Criticality,
            Criticality = request.Criticality, ChangedByUserId = userId, ChangedAt = clock.GetUtcNow(),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DbUpdateConcurrencyException("A classificação foi alterada por outro profissional.", ex);
        }
        row.Version++;
        row.Criticality = request.Criticality;
        return row;
    }

    public async Task<DataAvailabilityDto<PagedResultDto<CriticalityHistoryEntryDto>>> GetCriticalityHistoryAsync(int itemId,
        PageRequestDto pagination, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var history = db.ItemCriticalityChanges.Where(c => c.ItemId == itemId).OrderByDescending(c => c.Version)
            .Select(c => new CriticalityHistoryEntryDto { ItemId = c.ItemId, ChangedAt = c.ChangedAt, ChangedByUserId = c.ChangedByUserId,
                PreviousCriticality = c.PreviousCriticality, CurrentCriticality = c.Criticality, Reason = c.Reason });
        return new() { IsAvailable = true, Data = await PageAsync(history, pagination, cancellationToken) };
    }

    private static IQueryable<Item> Items(AppDbContext db, ItemFilterDto filter)
    {
        // Filhos de família não aparecem como produtos: a criticidade vale para o mestre.
        var query = db.Items.AsNoTracking()
            .Where(i => !db.ItemFamilyLinks.Any(l => l.ItemId == i.Id && l.Status == FamilyLinkStatus.Confirmed));
        if (filter.IsActive is bool active) query = query.Where(i => i.IsActive == active);
        if (filter.ItemType is { } type) query = query.Where(i => i.ItemType == type);
        if (filter.ItemIds is { } ids) query = query.Where(i => ids.Contains(i.Id));
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim().ToLowerInvariant();
            query = query.Where(i => i.Code.ToLower().Contains(term) || i.Name.ToLower().Contains(term));
        }
        return query;
    }

    private static IQueryable<ItemCriticalityDto> Rows(IQueryable<Item> items) =>
        from i in items
        from last in i.CriticalityChanges.OrderByDescending(c => c.Version).Take(1).DefaultIfEmpty()
        select new ItemCriticalityDto { Item = new() { ItemId = i.Id, Name = i.Name, Code = i.Code, Unit = i.Unit, ItemType = i.ItemType },
            Version = (int?)last.Version ?? 0, Criticality = last.Criticality };

    private static async Task<PagedResultDto<T>> PageAsync<T>(IQueryable<T> query, PageRequestDto pagination, CancellationToken token)
    {
        var size = Math.Clamp(pagination.PageSize, 1, 100);
        var count = await query.CountAsync(token);
        var page = Math.Clamp(pagination.PageNumber, 1, Math.Max(1, (int)Math.Ceiling(count / (decimal)size)));
        return new() { TotalCount = count, PageNumber = page, PageSize = size,
            Items = await query.Skip((page - 1) * size).Take(size).ToArrayAsync(token) };
    }
}
