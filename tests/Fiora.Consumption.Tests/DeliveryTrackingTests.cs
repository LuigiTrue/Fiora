using Microsoft.EntityFrameworkCore;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Models.Purchasing;
using Fiora.Services.Documents;
using Fiora.Services.Purchasing;
using Fiora.Services.Tracking;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Entregas das SCs: cotação, fornecedor, situação e anotações do comprador. Documentos, produtos e fornecedores inventados.</summary>
public class DeliveryTrackingTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }

    // ------------------------------------------------------------------ relatório da cotação (sintético, no arranjo do site de cotações)

    /// <summary>Dois fornecedores; o segundo continua numa página sem o bloco dele. A observação traz outro prazo, que não vale.</summary>
    private static byte[] Report(string solicitation = "(SOL.900001)", string term = "3 dias após a confirmação")
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        // A fonte padrão do PDF de teste não tem acentos; o leitor compara sem eles.
        void Put(PdfPageBuilder page, double x, double y, string text) => page.AddText(InvoiceRules.Normalize(text), 6, new PdfPoint(x, y), font);
        void Head(PdfPageBuilder page, string cnpj, string supplier, string delivery)
        {
            Put(page, 30, 800, "Cotação N. 7654321 COMPRA DE TESTE " + solicitation);
            Put(page, 30, 760, "CEP: 70000-000 " + supplier);
            Put(page, 30, 740, "DADOS DO FORNECEDOR CNPJ: " + cnpj);
            Put(page, 30, 700, "Dados da cotação");
            Put(page, 30, 690, "OBS: prazo de entrega 9 dias");
            Put(page, 300, 680, "Prazo de entrega: " + delivery);
        }
        void Titles(PdfPageBuilder page, double y)
        {
            Put(page, 26, y + 3.5, "Código do"); Put(page, 475, y + 3.5, "Confirmado");
            Put(page, 111, y, "Descrição"); Put(page, 306, y, "Quantidade"); Put(page, 359, y, "Valor unitário"); Put(page, 421, y, "Valor total");
            Put(page, 30, y - 3.5, "produto"); Put(page, 490, y - 3.5, "em");
        }
        void Item(PdfPageBuilder page, double y, string code, string name, string quantity, string unit, string price, string on)
        {
            Put(page, 81, y + 3.5, name); Put(page, 477, y + 3.5, on);
            Put(page, 33, y, code); Put(page, 247, y, "caixa c/ 100.0"); Put(page, 303, y, quantity); Put(page, 324, y, unit);
            Put(page, 366, y, "R$"); Put(page, 377, y, price); Put(page, 422, y, "R$"); Put(page, 433, y, "10,00"); Put(page, 550, y, "-");
            Put(page, 121, y - 3.5, "1ML"); Put(page, 486, y - 3.5, "16:06");
        }
        var first = builder.AddPage(PageSize.A4);
        Head(first, "11.222.333/0001-81", "ALFA DE TESTE LTDA", term);
        Titles(first, 600);
        Item(first, 580, "000123", "SORO DE TESTE", "1.000", "FR-1S", "4,7861", "10/12/2026");
        var second = builder.AddPage(PageSize.A4);
        Head(second, "44.555.666/0001-81", "BETA DE TESTE SA", "a combinar");
        Titles(second, 600);
        Item(second, 580, "4567", "COMPRIMIDO DE TESTE", "300", "CP", "0,2500", "11/12/2026");
        var third = builder.AddPage(PageSize.A4);
        Titles(third, 780);
        Item(third, 760, "89012", "AMPOLA DE TESTE", "50", "AMP-2S", "3,10", "12/12/2026");
        return builder.Build();
    }

    [Fact]
    public void QuotationReportGivesTermSupplierAndSolicitationNumber()
    {
        var read = QuotationReportPdf.Read(Report())!;
        Assert.Equal(("7654321", "900001"), (read.Quotation, read.Solicitation));
        Assert.Equal(["000123", "4567", "89012"], read.Items.Select(i => i.Code));
        Assert.Equal([1000m, 300m, 50m], read.Items.Select(i => i.Quantity!.Value));
        Assert.Equal([4.7861m, .25m, 3.1m], read.Items.Select(i => i.UnitPrice!.Value));
        Assert.Equal(["11222333000181", "44555666000181", "44555666000181"], read.Items.Select(i => i.Cnpj));
        Assert.Equal(["ALFA DE TESTE LTDA", "BETA DE TESTE SA", "BETA DE TESTE SA"], read.Items.Select(i => i.Supplier));
        Assert.Equal([new(2026, 12, 10), new(2026, 12, 11), new(2026, 12, 12)], read.Items.Select(i => i.ConfirmedOn!.Value));
        // Só o campo "Prazo de entrega" no formato conhecido vale; "a combinar" e a observação deixam o prazo em branco.
        Assert.Equal([3, null, null], read.Items.Select(i => i.TermDays));
        // O relatório traz o número da SC e uma tabela de produtos, mas não vira SC.
        Assert.Empty(SolicitationPdf.Read(Report()));
    }

    [Fact]
    public void SupplierNamesIgnoreAccentsCompanyTypeAndCommonWords()
    {
        Assert.True(SupplierNames.Same("RN Comércio de Produtos Hospitalares LTDA", "RN COMERCIO DE PRODUTOS HOSPITALARES"));
        Assert.True(SupplierNames.Same("F & F Distribuidora de Produtos Farmacêuticos Ltda.", "FF DISTRIBUIDORA DE PRODUTOS FARMACEUTICOS"));
        Assert.True(SupplierNames.Same("CIRURGICA FERNANDINA DE TESTE LTDA", "CIRURGICA FERNAND"));
        Assert.False(SupplierNames.Same("F & F Distribuidora de Produtos Farmacêuticos Ltda.", "XYZ DISTRIBUIDORA DE PRODUTOS FARMACEUTICOS"));
        Assert.False(SupplierNames.Same("LM3", "LM"));
        Assert.False(SupplierNames.Same("", "LM3"));
    }

    // ------------------------------------------------------------------ distribuição pelo fornecedor

    private static SolicitationProgress.Demand Demand(int id, int day, decimal quantity, string? supplier = null, bool quoted = true, DateOnly? end = null,
        DateOnly? ignore = null) => new(id, "123", new(2026, 12, day), end, "90000" + id, quantity, supplier == null ? null : [supplier], quoted, ignore);
    private static SolicitationProgress.Arrival Entry(int day, decimal quantity, string note, string supplier) =>
        new("000123", new(2026, 12, day), note, supplier, quantity, quantity, SolicitationProgress.FromEntry);

    [Fact]
    public void AnotherSupplierDoesNotDeliverTheSolicitation()
    {
        var result = SolicitationProgress.Allocate([Demand(1, 1, 100, "ALFA DE TESTE"), Demand(2, 5, 50, "BETA DE TESTE"), Demand(3, 6, 40)],
            [Entry(10, 60, "11", "BETA TESTE LTDA"), Entry(11, 40, "12", "ALFA DE TESTE LTDA"), Entry(12, 70, "13", "GAMA")]);
        // A nota da Beta pula a SC mais antiga, que é da Alfa, completa a da Beta e a sobra vai para a SC sem fornecedor conhecido.
        Assert.Equal((40m, 40m), (result[1].Received, result[1].Confirmed));
        Assert.Equal((50m, 50m), (result[2].Received, result[2].Confirmed));
        // Sem fornecedor na SC, a entrada abate o saldo mas não confirma a entrega.
        Assert.Equal((40m, 0m), (result[3].Received, result[3].Confirmed));
        Assert.Equal(["11", "13"], result[3].Arrivals.Select(a => a.Invoice));
        // O que a Gama trouxe além disso fica como aviso na SC mais antiga que ainda espera o produto.
        Assert.Equal(("13", 40m), (Assert.Single(result[1].Others).Invoice, result[1].Others[0].Quantity));
    }

    [Fact]
    public void WithoutQuotationTheDeliveryWaitsForConfirmation()
    {
        var result = SolicitationProgress.Allocate([Demand(1, 1, 10, "ALFA DE TESTE", quoted: false)], [Entry(3, 10, "11", "ALFA DE TESTE")]);
        Assert.Equal((10m, 0m), (result[1].Received, result[1].Confirmed));
        Assert.Equal(DeliveryStatus.AConfirmar, new LineState(10, result[1], LineTerms.None, false).Status);
    }

    [Fact]
    public void CancelledItemStopsReceivingAndPendingIgnoresWhatCameBefore()
    {
        var result = SolicitationProgress.Allocate([Demand(1, 1, 100, end: new(2026, 12, 9)), Demand(2, 5, 100, ignore: new(2026, 12, 10)), Demand(3, 6, 100)],
            [Entry(8, 30, "11", "ALFA"), Entry(10, 20, "12", "ALFA"), Entry(12, 25, "13", "ALFA")]);
        Assert.Equal([30m, 25m, 20m], new[] { 1, 2, 3 }.Select(id => result[id].Received));
    }

    [Fact]
    public void StatusFollowsTheInvoicesUnlessSomeoneSetsIt()
    {
        LineState State(decimal received, bool confirmed = true, DeliveryStatus? manual = null, bool closed = false) => new(10,
            new(received, null, Today, received == 0 ? [] : [new(SolicitationProgress.FromEntry, Today, "1", "ALFA", received, null, confirmed)], []),
            LineTerms.None with { Manual = manual }, closed);
        Assert.Equal((DeliveryStatus.Pendente, 10m), (State(0).Status, State(0).Missing));
        Assert.Equal((DeliveryStatus.EntregaParcial, 6m), (State(4).Status, State(4).Missing));
        Assert.Equal((DeliveryStatus.Recebido, 0m), (State(10).Status, State(10).Missing));
        Assert.Equal(DeliveryStatus.AConfirmar, State(10, confirmed: false).Status);
        Assert.Equal((DeliveryStatus.EntregaParcial, 10m), (State(0, manual: DeliveryStatus.EntregaParcial).Status, State(0, manual: DeliveryStatus.EntregaParcial).Missing));
        // Cancelado e Recebido marcados à mão tiram o item do trânsito, com qualquer saldo.
        Assert.Equal((DeliveryStatus.Cancelado, 0m), (State(4, manual: DeliveryStatus.Cancelado).Status, State(4, manual: DeliveryStatus.Cancelado).Missing));
        Assert.Equal((DeliveryStatus.Recebido, 0m), (State(4, manual: DeliveryStatus.Recebido).Status, State(4, manual: DeliveryStatus.Recebido).Missing));
        Assert.Equal((DeliveryStatus.Cancelado, 0m), (State(4, closed: true).Status, State(4, closed: true).Missing));
    }

    [Fact]
    public void LeadDeviationNeedsThreeCompleteDeliveriesOfTheSupplier()
    {
        LineState Delivered(string supplier, int days, DeliveryStatus? manual = null) => new(10,
            new(10, null, Today, [new(SolicitationProgress.FromEntry, Today, "1", supplier, 10, null, true)], []),
            LineTerms.None with { Supplier = supplier, ConfirmedOn = Today.AddDays(-days), Manual = manual }, false);
        var deviation = SolicitationDelivery.LeadDeviation([Delivered("ALFA DE TESTE", 4), Delivered("ALFA TESTE LTDA", 6), Delivered("ALFA DE TESTE", 8),
            Delivered("BETA DE TESTE", 1), Delivered("BETA DE TESTE", 9), Delivered("BETA DE TESTE", 5, DeliveryStatus.Cancelado)]);
        Assert.Equal(2m, deviation("Alfa de Teste"));
        Assert.Null(deviation("Beta de Teste"));

        var smooth = DemandPattern.Classify(Enumerable.Range(0, 52).Select(i => 10m + i % 3).ToList());
        var errors = new List<decimal> { 3, -3, 4, -4 };
        var with = ServiceLevel.Compute(smooth, "A", null, errors, [], 40, leadDeviation: 2, rate: 2);
        // σ = √(12,5 + (2 × 2)²) = √28,5.
        Assert.Equal(Math.Round(1.644854m * 5.338539m, 3), Math.Round(with.Reserve!.Value, 3));
        Assert.Null(ServiceLevel.Compute(smooth, "A", null, errors, [], 40).LeadDeviation);
    }

    [Theory]
    [InlineData("3704", "HEL - ALMOXARIFADO GERAL", "Almoxarifado")]
    [InlineData("3660", "HEL - CAF", "CAF")]
    [InlineData("1234", "ALMOXARIFADO DA OBRA", "ALMOXARIFADO DA OBRA")]
    [InlineData(null, "HEL - CAF", "CAF")]
    [InlineData(null, "HEL - ALMOXARIFADO GERAL", "Almoxarifado")]
    [InlineData(null, "LABORATORIO", "LABORATORIO")]
    [InlineData(null, null, "Não informado")]
    public void DestinationComesFromTheTitleSector(string? code, string? sector, string expected) =>
        Assert.Equal(expected, PurchaseSolicitationService.Destination(code, sector));

    [Fact]
    public void PeriodDefaultsToThreeMonthsAndRefusesMore()
    {
        Assert.Equal((new DateOnly(2026, 9, 21), Today), PurchaseSolicitationService.Period(null, null, Today));
        Assert.Equal((new DateOnly(2026, 6, 10), new DateOnly(2026, 9, 10)), PurchaseSolicitationService.Period(new(2026, 6, 10), null, Today));
        Assert.Equal((new DateOnly(2026, 5, 31), new DateOnly(2026, 8, 31)), PurchaseSolicitationService.Period(null, new(2026, 8, 31), Today));
        Assert.Equal(400, Assert.Throws<SupportingPdfException>(() => PurchaseSolicitationService.Period(new(2026, 9, 20), Today, Today)).Status);
        Assert.Equal(400, Assert.Throws<SupportingPdfException>(() => PurchaseSolicitationService.Period(Today, new(2026, 12, 1), Today)).Status);
    }

    // ------------------------------------------------------------------ anotações do comprador

    private static async Task<int> SeedAsync(Factory factory, string number = "900001", int day = 1, string? code = null, DateTimeOffset? closed = null)
    {
        await using var db = factory.CreateDbContext();
        var row = new PurchaseSolicitation
        {
            Number = number, Quotation = "7654321", IssuedOn = new(2026, 12, day), Deadline = new(2026, 12, 8), RequesterCode = "3704", Requester = "HEL - ALMOXARIFADO GERAL",
            Source = "Arquivo", FileName = "sc.pdf", ReadBy = "teste", ReadAt = new Clock().Now, ClosedAt = closed,
            Lines = [new() { Position = 1, Code = code ?? "000123", Description = "SORO DE TESTE", Unit = "FR", Quantity = 1000 }],
        };
        db.Add(row);
        if (!await db.Items.AnyAsync(i => i.Code == "000123")) db.Items.Add(new Item { Code = "000123", Name = "Soro de teste", Unit = "FR" });
        await db.SaveChangesAsync();
        return row.Id;
    }

    private static async Task EnterAsync(Factory factory, int day, decimal quantity, string note, string supplier)
    {
        await using var db = factory.CreateDbContext();
        var item = await db.Items.SingleAsync(i => i.Code == "000123");
        db.StockEntries.Add(new StockEntry { ItemId = item.Id, EntryDate = new(2026, 12, day), DocumentTypeCode = "1", ProductDescription = "Soro", Unit = "FR",
            Supplier = supplier, InvoiceNumber = note, Sector = "ALMOX", Quantity = quantity, TotalValue = quantity });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task TheQuotationFillsTheTermAndTheBuyerOverridesIt()
    {
        var factory = new Factory();
        var id = await SeedAsync(factory);
        var clock = new Clock();
        var reports = new QuotationReportService(factory, null!, null!, clock, NullLogger<QuotationReportService>.Instance);
        var service = new DeliveryTracking(factory, clock);
        async Task<DeliveryRow> Read() => Assert.Single((await service.ReadAsync(null, null, true, default)).Rows);

        var blank = await Read();
        Assert.Equal((null, null, DeliveryStatus.Pendente, "Almoxarifado", 13), (blank.Expected, blank.Supplier, blank.Status, blank.Destination, blank.DaysLate));

        var import = await reports.ImportAsync(QuotationReportPdf.Read(Report())!, "7654321", "cotacao.pdf", default);
        Assert.Contains("1 com prazo de entrega", import.Message);
        await Assert.ThrowsAsync<SupportingPdfException>(() => reports.ImportAsync(QuotationReportPdf.Read(Report())!, "1111111", "cotacao.pdf", default));
        var quoted = await Read();
        // Confirmado em 10/12 com 3 dias corridos de prazo.
        Assert.Equal((new DateOnly(2026, 12, 13), "Cotação", "ALFA DE TESTE LTDA", "Cotação", 8),
            (quoted.Expected, quoted.ExpectedFrom, quoted.Supplier, quoted.SupplierFrom, quoted.DaysLate));

        var saved = await service.SaveAsync(new(id, "000123", "FR", 0, new(2026, 12, 28), null, null, "  Remarcado por telefone "), "compras", default);
        Assert.Equal((new DateOnly(2026, 12, 28), "Comprador", "ALFA DE TESTE LTDA", "Remarcado por telefone", "compras", 1, 0),
            (saved.Expected, saved.ExpectedFrom, saved.Supplier, saved.Note, saved.ChangedBy, saved.Version, saved.DaysLate));
        // Quem abriu a tela antes não apaga a alteração do outro; salvar igual não cria versão.
        Assert.Equal(409, (await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync(new(id, "000123", "FR", 0, null, null, null, null), "outra", default))).Status);
        Assert.Equal(1, (await service.SaveAsync(new(id, "000123", "FR", 1, new(2026, 12, 28), null, "", "Remarcado por telefone"), "outra", default)).Version);
        // Apagar a data volta para a da cotação.
        var cleared = await service.SaveAsync(new(id, "000123", "FR", 1, null, null, null, null), "outra", default);
        Assert.Equal((new DateOnly(2026, 12, 13), "Cotação", 2), (cleared.Expected, cleared.ExpectedFrom, cleared.Version));
        var history = await service.HistoryAsync(id, "000123", "FR", default);
        Assert.Equal([(2, "outra", null), (1, "compras", new DateOnly(2026, 12, 28))], history.Select(h => (h.Version, h.By, h.Expected)));

        await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync(new(id, "000123", "FR", 2, new(2026, 11, 30), null, null, null), "compras", default));
        await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync(new(id, "000123", "FR", 2, null, DeliveryStatus.AConfirmar, null, null), "compras", default));
        Assert.Equal(404, (await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync(new(id, "999", "FR", 0, null, null, null, null), "compras", default))).Status);
    }

    [Fact]
    public async Task CancellingSendsLaterEntriesToTheNextSolicitation()
    {
        var factory = new Factory();
        var clock = new Clock { Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero) };
        var first = await SeedAsync(factory);
        var second = await SeedAsync(factory, "900002", 5, "123");
        var service = new DeliveryTracking(factory, clock);
        await EnterAsync(factory, 7, 300, "11", "ALFA DE TESTE");
        await service.SaveAsync(new(first, "000123", "FR", 0, null, DeliveryStatus.Cancelado, "ALFA DE TESTE", null), "compras", default);
        clock.Now = clock.Now.AddDays(5);
        // Mudar só a observação depois não muda o dia do cancelamento.
        await service.SaveAsync(new(first, "000123", "FR", 1, null, DeliveryStatus.Cancelado, "ALFA DE TESTE", "Não fornece mais"), "compras", default);
        await EnterAsync(factory, 12, 400, "12", "ALFA DE TESTE");
        await service.SaveAsync(new(second, "123", "FR", 0, new(2026, 12, 30), null, "Alfa de Teste Ltda", null), "compras", default);

        clock.Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);
        var rows = (await service.ReadAsync(null, null, true, default)).Rows.ToDictionary(r => r.Number);
        Assert.Equal((DeliveryStatus.Cancelado, 300m, 0m), (rows["900001"].Status, rows["900001"].Received, rows["900001"].Missing));
        Assert.Equal((DeliveryStatus.EntregaParcial, 400m, 600m), (rows["900002"].Status, rows["900002"].Received, rows["900002"].Missing));
        await using var db = factory.CreateDbContext();
        var open = Assert.Single(await OpenSolicitations.ReadAsync(db, Today, default));
        Assert.Equal(("900002", 600m, new DateOnly(2026, 12, 30)), (open.Number, open.Missing, open.Expected));
    }

    [Fact]
    public async Task ClosedSolicitationRefusesChanges()
    {
        var factory = new Factory();
        var id = await SeedAsync(factory, closed: new Clock().Now);
        var service = new DeliveryTracking(factory, new Clock());
        Assert.Equal(DeliveryStatus.Cancelado, Assert.Single((await service.ReadAsync(null, null, true, default)).Rows).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<TrackingException>(() => service.SaveAsync(new(id, "000123", "FR", 0, null, null, null, "x"), "compras", default))).Status);
    }

    [Fact]
    public async Task ReportIsReadAgainOnlyWhenTheFileChanges()
    {
        var factory = new Factory();
        var reports = new QuotationReportService(factory, null!, null!, new Clock(), NullLogger<QuotationReportService>.Instance);
        var downloads = 0;
        Task<byte[]> Download(string id, CancellationToken token) { downloads++; return Task.FromResult(Report()); }
        PurchaseSolicitationService.FolderFile File(int day) => new("rel", "Cotacao_7654321_relatorio.pdf", 1000, new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero));
        Assert.False(await reports.ReadAsync("7654321", null, Download, default));
        await using (var db = factory.CreateDbContext()) Assert.Contains("ainda não está na pasta", (await db.Set<QuotationReport>().SingleAsync()).Error);
        Assert.True(await reports.ReadAsync("7654321", File(10), Download, default));
        Assert.False(await reports.ReadAsync("7654321", File(10), Download, default));
        Assert.True(await reports.ReadAsync("7654321", File(12), Download, default));
        Assert.Equal(2, downloads);
        // Relatório de outra cotação salvo na pasta errada não conta.
        Assert.False(await reports.ReadAsync("1111111", File(12), Download, default));
        await using var context = factory.CreateDbContext();
        Assert.Equal(3, await context.Set<QuotationOffer>().CountAsync());
        Assert.Equal("O relatório da pasta é de outra cotação.", (await context.Set<QuotationReport>().SingleAsync(r => r.Quotation == "1111111")).Error);
    }
}

public class SolicitationTransitTests(ConsumptionDatabase database) : IClassFixture<ConsumptionDatabase>
{
    [PostgresFact]
    public async Task OpenSolicitationsFeedTheNextPurchaseRequestAsTransit()
    {
        await database.ClearAsync();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));
        await using var db = database.CreateDbContext();
        var item = new Item { Code = "0042", Name = "Luva", Unit = "CX", ItemType = ItemType.Material, CreatedAt = DateTime.UtcNow };
        db.Add(item);
        db.Add(new DailyConsumption { Item = item, Date = today.AddDays(-1), Quantity = 2 });
        PurchaseSolicitation Request(string number, int days, decimal quantity) => new()
        {
            Number = number, Quotation = "1234567", IssuedOn = today.AddDays(-days), Source = "Arquivo", FileName = "sc.pdf", ReadBy = "teste", ReadAt = DateTimeOffset.UtcNow,
            Lines = [new() { Position = 1, Code = "42", Description = "Luva", Unit = "CX", Quantity = quantity }],
        };
        db.AddRange(Request("77", 20, 40), Request("78", 2, 10), Request("79", 200, 500));
        await db.SaveChangesAsync();
        var tracking = new DeliveryTracking(database, TimeProvider.System);
        var rows = (await tracking.ReadAsync(null, null, true, default)).Rows.ToDictionary(r => r.Number);
        Assert.Equal(["77", "78"], rows.Keys.Order());
        var saved = await tracking.SaveAsync(new(rows["78"].SolicitationId, "42", "CX", 0, today.AddDays(5), null, "Alfa de teste", null), "compras", default);
        Assert.Equal((today.AddDays(5), 1), (saved.Expected, saved.Version));

        var requests = new PurchaseRequestService(database, TimeProvider.System);
        var policies = Sections.Current.Select(_ => new Coverage()).ToArray();
        var next = new PurchaseRequest { Id = Guid.NewGuid(), Owner = "Compras", Description = "Seguinte", Reference = today };
        await requests.CreateAsync(next, policies);
        var section = Sections.FromType(ItemType.Material);
        await requests.GenerateAsync(next.Id, 0, section, policies[section]);
        var view = await requests.OpenAsync(next.Id);
        // Só a SC com data prevista no horizonte desconta da sugestão; a sem data vira alerta e a de 200 dias fica fora.
        Assert.Equal(10m, Assert.Single(view.Lines).Incoming);
        var detail = await requests.DetailAsync(next.Id, item.Id, view.Header.Version);
        Assert.True(detail.Evidence.OrdersChecked);
        Assert.Contains("Em trânsito pelas SCs abertas: 78.", detail.Alerts);
        Assert.Contains("SC sem data prevista futura, fora do trânsito: 77.", detail.Alerts);
    }
}
