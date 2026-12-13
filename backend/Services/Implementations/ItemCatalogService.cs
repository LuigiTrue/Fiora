using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Identity;
using Fiora.Models;
using Fiora.Services.Interfaces;

namespace Fiora.Services.Implementatios;

public sealed class ItemCatalogService(IDbContextFactory<AppDbContext> factory, IHttpContextAccessor http) : IItemCatalogService
{
    public bool CanEdit => http.HttpContext?.User.IsInRole(AuthRoles.Admin) == true || http.HttpContext?.User.IsInRole(AuthRoles.Farmacia) == true || http.HttpContext?.User.IsInRole(AuthRoles.Almoxarifado) == true;

    public async Task<CatalogLocation[]> LocationsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Locations.OrderBy(l => l.Name).ThenBy(l => l.Code)
            .Select(l => new CatalogLocation(l.Id, l.Code, l.Name, l.IsActive,
                db.Set<ItemCatalogSettings>().Count(s => s.DefaultLocationId == l.Id))).ToArrayAsync();
    }

    public async Task<CatalogMatch[]> SearchAsync(string term, int? location = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.Items.AsNoTracking();
        if (location.HasValue) query = query.Where(i => i.CatalogSettings!.DefaultLocationId == location);
        term = term.Trim().ToLowerInvariant();
        if (term.Length > 0) query = query.Where(i => i.Code.ToLower().Contains(term) || i.Name.ToLower().Contains(term));
        return await query.OrderByDescending(i => i.Code.ToLower() == term).ThenBy(i => i.Name).ThenBy(i => i.Code)
            .Select(i => new CatalogMatch(i.Id, i.Code, i.Name)).Take(26).ToArrayAsync();
    }

    public async Task<ItemCatalogForm?> ReadAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Items.Where(i => i.Id == id).Select(i => new ItemCatalogForm
        {
            Id = i.Id, Code = i.Code, Name = i.Name, Unit = i.Unit, ItemType = i.ItemType,
            Version = i.CatalogSettings == null ? 0 : i.CatalogSettings.Version,
            DefaultLocationId = i.CatalogSettings!.DefaultLocationId,
            MaximumStock = i.CatalogSettings!.MaximumStock,
            MillilitersPerPackage = i.CatalogSettings.MillilitersPerPackage
        }).SingleOrDefaultAsync();
    }

    public async Task SaveAsync(ItemCatalogForm form)
    {
        if (!CanEdit) throw new UnauthorizedAccessException("Seu perfil permite apenas consultar o catálogo.");
        var code = form.Code.Trim();
        var name = form.Name.Trim();
        var unit = form.Unit.Trim();
        if (code.Length is 0 or > 50 || name.Length is 0 or > 255 || unit.Length is 0 or > 100 || !Enum.IsDefined(form.ItemType))
            throw new ArgumentException("Confira o código, a descrição, o tipo e a unidade de consumo.");
        if (form.MaximumStock is <= 0) throw new ArgumentException("O estoque máximo deve ser maior que zero.");
        if (form.MillilitersPerPackage is <= 0 || (form.MillilitersPerPackage.HasValue && !unit.Equals("mL", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A conversão exige consumo em mL e um volume de embalagem maior que zero.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        // Serializa alterações de cadastro com as importações que também criam ou atualizam itens.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1380997444)");
        Item item;
        if (form.Id == 0)
        {
            if (await db.Items.AnyAsync(i => i.Code == code)) throw new ArgumentException("Já existe um item com este código.");
            item = new Item { Code = code, CreatedAt = DateTime.UtcNow };
            db.Items.Add(item);
        }
        else
        {
            item = await db.Items.Include(i => i.CatalogSettings).SingleOrDefaultAsync(i => i.Id == form.Id)
                ?? throw new ArgumentException("Item não encontrado.");
            if ((item.CatalogSettings?.Version ?? 0) != form.Version)
                throw new ArgumentException("O cadastro foi atualizado em outra sessão. Abra o item novamente para editar.");
        }
        var previousLocationId = item.CatalogSettings?.DefaultLocationId;
        if (form.DefaultLocationId is int location && !await db.Locations.AnyAsync(l => l.Id == location &&
                (l.IsActive || l.Id == previousLocationId)))
            throw new ArgumentException("Escolha um estoque ativo.");
        item.Name = name;
        item.Unit = form.MillilitersPerPackage.HasValue ? "mL" : unit;
        item.ItemType = form.ItemType;
        item.UpdatedAt = DateTime.UtcNow;
        item.CatalogSettings ??= new();
        item.CatalogSettings.DefaultLocationId = form.DefaultLocationId;
        item.CatalogSettings.LocationOnly = false;
        item.CatalogSettings.MaximumStock = form.MaximumStock;
        item.CatalogSettings.MillilitersPerPackage = form.MillilitersPerPackage;
        item.CatalogSettings.Version++;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        form.Id = item.Id;
        form.Version = item.CatalogSettings.Version;
    }
}
