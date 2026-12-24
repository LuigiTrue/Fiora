using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Analytics;
using Fiora.Services.Import;
using Fiora.Services.Tracking;

namespace Fiora.Consumption.Tests;

/// <summary>
/// Hospital sintético para os testes de acesso. A copa (2001) é da nutrição; a farmácia (997) tem o nome de sigilo. O que a
/// nutrição não pode ver leva SEGREDO no nome, ou as quantidades <see cref="HiddenQuantity"/> e <see cref="HiddenShare"/>.
/// </summary>
internal sealed class AccessHospital
{
    public const string Secret = "SEGREDO", HiddenStock = "SIGILO";
    /// <summary>Saldo dos produtos fora do acesso e do produto dividido na farmácia.</summary>
    public const int HiddenQuantity = 98765, HiddenShare = 12345;

    public static readonly DateOnly Today = ReportCalendar.Today(TimeProvider.System);

    public int Kitchen, Pharmacy, Nutrition, Drug;
    /// <summary>Tipo e estoque liberados.</summary>
    public int Diet;
    /// <summary>Permitido, mas também vinculado à farmácia.</summary>
    public int Divided;
    /// <summary>Estoque liberado, tipo não.</summary>
    public int WrongType;
    /// <summary>Tipo liberado, estoque não. Tem saldo na copa, sem vínculo.</summary>
    public int WrongStock;
    public int NoType, NoStock, Outsider;
    public int Invoice, MixedRequest, HiddenRequest;
    public Guid HiddenPick, DietPick;
    public int[] Hidden => [WrongType, WrongStock, NoType, NoStock, Outsider];

    public static async Task<AccessHospital> CreateAsync(IDbContextFactory<AppDbContext> store)
    {
        await using var db = await store.CreateDbContextAsync();
        var h = new AccessHospital();
        var now = DateTime.UtcNow;
        var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);

        var kitchen = new Location { Code = "2001", Name = "COPA DA NUTRICAO", PurchaseRole = PurchaseStockRole.Purchase };
        var pharmacy = new Location { Code = "997", Name = "FARMACIA " + HiddenStock, PurchaseRole = PurchaseStockRole.Purchase };
        var block = new Location { Code = "998", Name = "BLOCO " + HiddenStock, PurchaseRole = PurchaseStockRole.Purchase };
        var hub = new Location { Code = "1059", Name = "FRACIONAMENTO " + HiddenStock, PurchaseRole = PurchaseStockRole.Purchase };
        db.AddRange(kitchen, pharmacy, block, hub);
        var nutrition = new CatalogType { Name = "Nutrição", Key = "NUTRICAO", Kind = ProductKind.Material };
        var drug = new CatalogType { Name = "Remédio de teste", Key = "REMEDIO DE TESTE", Kind = ProductKind.Medication };
        db.AddRange(nutrition, drug);
        await db.SaveChangesAsync();
        (h.Kitchen, h.Pharmacy, h.Nutrition, h.Drug) = (kitchen.Id, pharmacy.Id, nutrition.Id, drug.Id);

        async Task<int> Product(string code, string name, CatalogType? type, Location[] links, (Location Stock, decimal Quantity)[] balances)
        {
            var item = new Item { Code = code, Name = name, Unit = "UN", ItemType = ItemType.ClinicalNutritionAndFormulas, CreatedAt = now };
            db.Add(item);
            await db.SaveChangesAsync();
            db.Add(new ItemClassification { ItemId = item.Id, TypeId = type?.Id, Kind = type?.Kind ?? ProductKind.Material, UpdatedAt = now, UpdatedBy = "teste" });
            db.AddRange(links.Select(l => new ItemStockLink { ItemId = item.Id, LocationId = l.Id }));
            var batch = new Batch { ItemId = item.Id, BatchNumber = "LOTE " + name, Validity = Today.AddDays(20).ToDateTime(default, DateTimeKind.Utc), CreatedAt = now };
            foreach (var (stock, quantity) in balances)
            {
                db.Add(new StockBalance { ItemId = item.Id, Batch = batch, LocationId = stock.Id, Quantity = quantity, UpdatedAt = now });
                foreach (var day in new[] { -30, -1 })
                    db.Add(new StockSnapshot { Day = Today.AddDays(day), ItemId = item.Id, LocationId = stock.Id, BatchNumber = batch.BatchNumber,
                        Validity = Today.AddDays(-2), Quantity = quantity, Unit = "UN", CapturedAt = now });
                db.Add(new LocationStockCheck { Id = Guid.NewGuid(), StockCode = stock.Code, ItemId = item.Id, Day = Today, Book = quantity,
                    Counted = quantity - 1, Unit = "UN", Actor = "teste " + name });
            }
            for (var day = 1; day <= 100; day++) db.Add(new DailyConsumption { ItemId = item.Id, Date = Today.AddDays(-day), Quantity = 3 });
            for (var back = 0; back < 7; back++)
            {
                var m = month.AddMonths(-back);
                db.Add(new MonthlyConsumption { ItemId = item.Id, Year = m.Year, Month = m.Month, TotalQuantity = 90, AverageDailyConsumption = 3, RecordedDays = 30, IsComplete = true });
                // Produto sem tipo fica sem preço no último mês: aparece na saúde dos dados de quem pode vê-lo.
                if (back > 0 || type != null) db.Add(new MonthlyItemPrice { ProductCode = code, ReferenceMonth = m, ReportMonth = m, UnitPurchasePrice = back == 0 ? 9 : 2 });
                foreach (var (sector, label) in new[] { ("012", "UTI ADULTO"), ("013", "ENFERMARIA") })
                    db.Add(new SectorConsumption { ReferenceMonth = m, ProductCode = code, SectorCode = sector, SectorName = label, Quantity = 45, Value = 90 });
            }
            db.Add(new ItemCriticalityChange { ItemId = item.Id, Version = 1, Criticality = XyzCriticality.Z, ChangedByUserId = "", ChangedAt = now, Reason = "MOTIVO " + name });
            await db.SaveChangesAsync();
            return item.Id;
        }

        h.Diet = await Product("077001", "DIETA ENTERAL", nutrition, [kitchen], [(kitchen, 7)]);
        h.Divided = await Product("077002", "MODULO DE PROTEINA", nutrition, [kitchen, pharmacy], [(kitchen, 11), (pharmacy, HiddenShare)]);
        h.WrongType = await Product("088001", Secret + " TIPO", drug, [kitchen], [(kitchen, HiddenQuantity)]);
        h.WrongStock = await Product("088002", Secret + " ESTOQUE", nutrition, [pharmacy], [(kitchen, HiddenQuantity), (pharmacy, HiddenQuantity)]);
        h.NoType = await Product("088003", Secret + " SEM TIPO", null, [kitchen], [(kitchen, HiddenQuantity)]);
        h.NoStock = await Product("088004", Secret + " SEM VINCULO", nutrition, [], [(kitchen, HiddenQuantity)]);
        h.Outsider = await Product("088005", Secret + " FARMACIA", drug, [pharmacy, block, hub], [(pharmacy, 1), (block, 2), (hub, HiddenQuantity)]);

        var items = await db.Items.ToListAsync();
        var import = new StockEntryImport { Id = Guid.NewGuid(), ReferenceMonth = month, SourceFileName = "entradas.csv", ImportedAt = now, EntryCount = items.Count };
        db.Add(import);
        db.AddRange(items.Select(i => new StockEntry { ImportId = import.Id, ItemId = i.Id, EntryDate = Today.AddDays(-9), DocumentTypeCode = "1", ProductDescription = i.Name,
            Unit = "UN", Supplier = "FORNECEDOR " + i.Name, InvoiceNumber = "1", Sector = "1", AverageCost = 1, UnitPrice = 2, Quantity = 5, TotalValue = 10 }));
        db.AddRange(new ConsumptionImportRecord { Id = Guid.NewGuid(), ReferenceMonth = month, RecordedThrough = month.AddMonths(1).AddDays(-1), SourceFileName = "consumo.csv", ImportedAt = now },
            new FinancialImportRecord { Id = Guid.NewGuid(), ReferenceMonth = month, SourceFileName = "financeiro.csv", ImportedAt = now });

        // Uma SC com produtos dos dois setores, com o código sem os zeros à esquerda, e outra só da farmácia.
        PurchaseSolicitation Request(string number, params Item[] lines) => new()
        {
            Number = number, IssuedOn = Today.AddDays(-20), Deadline = Today.AddDays(-3), Requester = "SOLICITANTE", Source = "drive", FileId = "arquivo-" + number,
            FileName = $"SC {number}.pdf", ReadBy = "teste", ReadAt = now, Total = HiddenQuantity,
            Lines = lines.Select((i, n) => new PurchaseSolicitationLine { Position = n, Code = i.Code.TrimStart('0'), Description = i.Name, Unit = "UN", Quantity = 30,
                LastSupplier = "FORNECEDOR " + i.Name, LastPrice = 2 }).ToList(),
        };
        var visible = items.Where(i => !i.Name.StartsWith(Secret)).ToArray();
        var hidden = items.Where(i => i.Name.StartsWith(Secret)).ToArray();
        var mixed = Request("700001", items.ToArray());
        var only = Request("700002", hidden);
        db.AddRange(mixed, only);
        await db.SaveChangesAsync();
        (h.MixedRequest, h.HiddenRequest) = (mixed.Id, only.Id);
        db.AddRange(items.Select(i => new SolicitationItemUpdate { SolicitationId = mixed.Id, Code = i.Code.TrimStart('0'), Unit = "UN", Version = 1, Expected = Today.AddDays(9),
            Supplier = "FORNECEDOR " + i.Name, Note = "NOTA " + i.Name, CreatedBy = "teste", CreatedAt = now }));
        db.AddRange(mixed.Lines.Select(l => new SolicitationReceipt { SolicitationId = mixed.Id, LineId = l.Id, InvoiceKey = "chave", InvoiceNumber = "900", Supplier = "FORNECEDOR",
            ProductCode = "X", Description = "NOTA " + l.Description, Unit = "UN", Quantity = 2, Counted = 2, SameUnit = true, CheckedBy = "teste", CheckedAt = now }));

        var invoice = new Danfe { DanfeNumber = "900", Supplier = new() { Name = "FORNECEDOR" }, Value = 10, Issued = Today.AddDays(-2), Origin = "Fiora", Series = "1",
            TrelloId = "cartao", TrelloStage = "Aguardando", Operation = "Aguardando" };
        invoice.Issues.Add(new() { Kind = InvoiceRules.Checklist, Description = "Dar entrada", State = "Aberta", Evidence = "Dar entrada no Soul MV", Source = "Trello", Identified = now });
        invoice.Events.Add(new() { Kind = "Abertura", Source = "Trello", Author = "teste", Detail = "x", Created = now, Day = Today, ExternalId = "origem/quadro/cartao" });
        db.Add(invoice);
        var tracking = await db.Set<InvoiceSettings>().SingleOrDefaultAsync();
        if (tracking == null) db.Add(tracking = new() { Id = 1 });
        tracking.ListStages = """{"quadro":"Origem"}""";
        await db.SaveChangesAsync();
        h.Invoice = invoice.Id;
        db.AddRange(items.Select(i => new InvoiceProduct { DanfeId = invoice.Id, ItemId = i.Id, Quantity = 5, ReceivedOn = Today.AddDays(-1), CreatedBy = "teste", CreatedAt = now }));

        ReplenishmentPick Pick(int item) => new() { Id = Guid.NewGuid(), Destination = "997", Source = "1059", ItemId = item, Unit = "UN", Quantity = 1, At = now, Actor = "teste" };
        var (a, b) = (Pick(h.Outsider), Pick(h.Divided));
        db.AddRange(a, b);
        (h.HiddenPick, h.DietPick) = (a.Id, b.Id);

        var kit = new KitType { Name = "CARRINHO DE TESTE", ConfirmedAt = now, ConfirmedBy = "teste", Locations = [kitchen] };
        db.Add(kit);
        await db.SaveChangesAsync();
        db.AddRange(items.Select(i => new KitComponent { KitTypeId = kit.Id, ItemId = i.Id, Quantity = 2 }));
        var position = new StockPositionImport { Id = Guid.NewGuid(), PositionDate = Today.AddDays(-1), SourceFileName = "posicao.csv", ImportedAt = now, ImportedBy = "teste", Total = HiddenQuantity };
        position.Lines.AddRange(from i in items from code in new[] { "2001", "997" } select new StockPositionLine { Code = i.Code, ItemId = i.Id, Name = i.Name, StockCode = code,
            Unit = "UN", Species = "E", Class = "C", Subclass = "S", Quantity = 1, AverageCost = 1, Value = 1 });
        db.Add(position);
        db.Add(new CriticalDismissal { ItemId = h.Outsider, Reason = Secret + " RETIRADO", DismissedBy = "teste", DismissedAt = now, ReturnsOn = Today.AddDays(9) });
        db.Add(new ItemFamilyLink { ItemId = h.WrongType, MasterItemId = h.Outsider, Status = FamilyLinkStatus.Confirmed, DecidedBy = "teste", DecidedAt = now });
        await db.SaveChangesAsync();
        return h;
    }
}
