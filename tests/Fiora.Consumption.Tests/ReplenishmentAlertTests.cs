using Fiora.Domain.Entities;
using Fiora.Services.Replenishment;
using Xunit;

namespace Fiora.Consumption.Tests;

/// <summary>Avisos da reposição com dados sintéticos. Ver docs/reposicao.md.</summary>
public class ReplenishmentAlertTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);
    private const string Pharmacy = "997", Surgical = "998", Hub = "1059", Caf = "999";
    private static readonly DateOnly NoExpiry = DateOnly.FromDateTime(Batch.NoExpiry);

    /// <summary>Por padrão vinculado só ao 997, com consumo de 3 por dia.</summary>
    private static DailyPlanner.Product Product(decimal? pharmacy = 3, decimal? surgical = null, decimal step = 1, bool mismatch = false,
        int id = 1, string name = "DIPIRONA 500MG/ML 2ML")
    {
        var rates = new Dictionary<string, SiteRate>();
        if (pharmacy != null || mismatch) rates[Pharmacy] = new(pharmacy, null, mismatch);
        if (surgical != null) rates[Surgical] = new(surgical, null, false);
        string[] destinations = surgical == null ? [Pharmacy] : [Pharmacy, Surgical];
        return new(id, id.ToString("0000"), name, step == 1 ? "AMP" : "mL", ProductKind.Medication, false, step, rates, new Dictionary<string, decimal>(), destinations);
    }

    private static DailyPlanner.Balance Lot(string site, string batch, int days, decimal quantity) =>
        new(site, batch, Today.AddDays(days), quantity);

    private static string Lots(ReplenishmentAlert alert) =>
        string.Join(",", alert.Lots.Select(l => $"{l.Batch}={l.Quantity:0.###}{(l.Left is decimal left ? $"/{left:0.###}" : "")}"));

    [Fact]
    public void ExpiredAndNegativeLotsShowUpInAnyOfTheThreeStocks()
    {
        var alerts = ReplenishmentAlertRules.Lots(Product(), [
            Lot(Surgical, "V2", -1, 5), Lot(Surgical, "V1", -3, 2), Lot(Hub, "V0", -1, 0), Lot(Caf, "VC", -10, 40),
            Lot(Pharmacy, "N1", 60, -4), new(Pharmacy, Batch.Untracked, NoExpiry, -2), Lot(Pharmacy, "OK", 0, 3)], Today).ToList();
        // O 998 não está vinculado, mas lote vencido com saldo aparece; a CAF fica fora e lote zerado não conta.
        var expired = Assert.Single(alerts, a => a.Kind == ReplenishmentAlertKind.Expired);
        Assert.Equal((Surgical, ReplenishmentAlertLevel.Critical, "V1=2,V2=5"), (expired.Site, expired.Level, Lots(expired)));
        Assert.Equal(Today.AddDays(-3), expired.Lots[0].Expiry);
        var negative = Assert.Single(alerts, a => a.Kind == ReplenishmentAlertKind.NegativeBalance);
        Assert.Equal((Pharmacy, ReplenishmentAlertLevel.Warning, $"N1=-4,{Batch.Untracked}=-2"), (negative.Site, negative.Level, Lots(negative)));
        Assert.Equal([Today.AddDays(60), null], negative.Lots.Select(l => l.Expiry));
        // O lote que vence hoje (3 no consumo de 3 por dia) acaba a tempo.
        Assert.DoesNotContain(alerts, a => a.Kind == ReplenishmentAlertKind.ExpiresUnused);
    }

    [Fact]
    public void ProjectsFefoConsumptionToFindLotsThatExpireBeforeTheyRunOut()
    {
        // 3 por dia no 997: A (5 dias, hoje incluído) sai 15 e sobram 5; B começa no 6º dia e tem 6 dias até vencer: sai 18 e
        // sobram 12. C vence depois da janela de 30 dias; o lote sem validade e o vencido ficam fora da conta.
        var alerts = ReplenishmentAlertRules.Lots(Product(), [
            Lot(Pharmacy, "C", 40, 100), Lot(Pharmacy, "B", 10, 30), Lot(Pharmacy, "A", 4, 20), Lot(Pharmacy, "X", -1, 9),
            new(Pharmacy, Batch.Untracked, NoExpiry, 50)], Today).ToList();
        var unused = Assert.Single(alerts, a => a.Kind == ReplenishmentAlertKind.ExpiresUnused);
        Assert.Equal((Pharmacy, "A=20/5,B=30/12", 17m, 3m), (unused.Site, Lots(unused), unused.Amount, unused.Rate));

        // O 1059 consome o que o 997 e o 998 consomem (3 + 1): H tem 10 dias e sobram 10. O 998 sem vínculo não é projetado.
        alerts = ReplenishmentAlertRules.Lots(Product(surgical: 1), [Lot(Hub, "H", 9, 50), Lot(Hub, "H2", 9, 40)], Today).ToList();
        unused = Assert.Single(alerts);
        Assert.Equal((Hub, "H=50/10,H2=40/40", 50m, 4m), (unused.Site, Lots(unused), unused.Amount, unused.Rate));
        alerts = ReplenishmentAlertRules.Lots(Product(), [Lot(Surgical, "S", 3, 50)], Today).ToList();
        Assert.Empty(alerts);

        // Sem consumo, o lote inteiro sobra. Em mL, a sobra é contada em embalagens inteiras: abaixo de uma, nada.
        unused = Assert.Single(ReplenishmentAlertRules.Lots(Product(pharmacy: null), [Lot(Hub, "Z", 20, 7)], Today));
        Assert.Equal(("Z=7/7", (decimal?)null), (Lots(unused), unused.Rate));
        unused = Assert.Single(ReplenishmentAlertRules.Lots(Product(pharmacy: 100, step: 500), [Lot(Pharmacy, "SF", 1, 1250)], Today));
        Assert.Equal(("SF=1250/1000", 1000m), (Lots(unused), unused.Amount));
        Assert.Empty(ReplenishmentAlertRules.Lots(Product(pharmacy: 100, step: 500), [Lot(Pharmacy, "SF", 1, 650)], Today));
    }

    private static readonly DateOnly[] Days = [Today.AddDays(-2), Today.AddDays(-1), Today];

    private static ReplenishmentAlertRules.SnapshotLot Photo(int day, string site, string batch, int expiry, decimal quantity, int item = 1) =>
        new(Today.AddDays(day), site, item, batch, Today.AddDays(expiry), quantity);

    private static readonly Dictionary<int, ReplenishmentAlertRules.Item> Items = new()
    {
        [1] = new(1, "0001", "DIPIRONA 500MG/ML 2ML", "AMP"), [2] = new(2, "0002", "CEFAZOLINA 1G", "FA"),
    };

    [Fact]
    public void FefoOrderNeedsAnEarlierLotThatStayedInStock()
    {
        var alerts = ReplenishmentAlertRules.FefoOrder([
            // 997: saíram 3 do B enquanto o A, que vence antes, ficou parado; depois o A começou a sair.
            Photo(-2, Pharmacy, "A", 30, 10), Photo(-2, Pharmacy, "B", 90, 8),
            Photo(-1, Pharmacy, "A", 30, 10), Photo(-1, Pharmacy, "B", 90, 5),
            Photo(0, Pharmacy, "A", 30, 4), Photo(0, Pharmacy, "B", 90, 5),
            // 998: a quebra aconteceu, mas o lote que devia sair já acabou.
            Photo(-2, Surgical, "A", 30, 3), Photo(-2, Surgical, "B", 90, 2), Photo(-1, Surgical, "A", 30, 3), Photo(-1, Surgical, "B", 90, 1),
            // 1059: o lote mais curto venceu antes de o mais longo sair; mesma validade não é quebra.
            Photo(-2, Hub, "V", -2, 20), Photo(-2, Hub, "L", 60, 9), Photo(-1, Hub, "V", -2, 20), Photo(-1, Hub, "L", 60, 2),
            Photo(0, Hub, "V", -2, 20), Photo(0, Hub, "L", 60, 2),
            Photo(-1, Hub, "E1", 60, 5, item: 2), Photo(-1, Hub, "E2", 60, 5, item: 2), Photo(0, Hub, "E1", 60, 5, item: 2), Photo(0, Hub, "E2", 60, 1, item: 2),
            // Sem lote nem validade: não entra na ordem.
            Photo(-1, Pharmacy, Batch.Untracked, 9000, 10, item: 2), Photo(-1, Pharmacy, "F", 20, 4, item: 2),
            new(Today, Pharmacy, 2, Batch.Untracked, NoExpiry, 10), Photo(0, Pharmacy, "F", 20, 1, item: 2),
            // Produto fora da reposição.
            Photo(-1, Pharmacy, "A", 30, 10, item: 3), Photo(-1, Pharmacy, "B", 90, 8, item: 3), Photo(0, Pharmacy, "A", 30, 10, item: 3),
        ], Days, Items).ToList();
        var fefo = Assert.Single(alerts);
        Assert.Equal((ReplenishmentAlertKind.FefoOrder, ReplenishmentAlertLevel.Warning, Pharmacy, 1, "B=3", Today.AddDays(-1)),
            (fefo.Kind, fefo.Level, fefo.Site, fefo.ItemId, Lots(fefo), fefo.Day));
        Assert.Equal(new ReplenishmentAlertLot("A", Today.AddDays(30), 4), fefo.First);
        Assert.Equal(Today.AddDays(90), fefo.Lots[0].Expiry);

        // Com um espelho só não há saída para comparar.
        Assert.Empty(ReplenishmentAlertRules.FefoOrder([Photo(0, Pharmacy, "A", 30, 10)], [Today], Items));
    }

    [Fact]
    public void FlagsLowAccuracyAndStockInTheWrongPlace()
    {
        var accuracy = ReplenishmentAlertRules.Accuracy([
            new(Pharmacy, 1, 3, 2), new(Surgical, 1, 20, 19), new(Hub, 3, 5, 0), new(Hub, 2, 0, 0)], Items).ToList();
        var low = Assert.Single(accuracy);
        Assert.Equal((Pharmacy, 1, 3, 2), (low.Site, low.ItemId, low.Checks!.Value, low.Matches!.Value));

        ReplenishmentAlertRules.Placement Place(string site, decimal quantity, string[] linked, bool controlled = false, bool direct = false) =>
            new(Items[1], site, quantity, [new("L1", Today.AddDays(30), quantity)], controlled, direct, linked);
        var alerts = ReplenishmentAlertRules.Placements([
            Place(Hub, 50, [Pharmacy], controlled: true), Place(Pharmacy, 9, [Pharmacy], controlled: true),
            Place(Hub, 4, [Pharmacy], direct: true), Place(Surgical, 2, [Pharmacy], direct: true),
            Place(Surgical, 10, [Pharmacy]), Place(Hub, 7, [Surgical]), Place(Hub, 3, ["2001"]), Place(Pharmacy, 0, [Surgical])]).ToList();
        Assert.Equal(["ControlledInHub:1059:50", "DirectInHub:1059:4", "UnlinkedBalance:998:10", "UnlinkedBalance:1059:3"],
            alerts.Select(a => $"{a.Kind}:{a.Site}:{a.Amount:0.###}"));
        Assert.Equal([ReplenishmentAlertLevel.Warning, ReplenishmentAlertLevel.Warning, ReplenishmentAlertLevel.Info, ReplenishmentAlertLevel.Info],
            alerts.Select(a => a.Level));
        Assert.Equal("L1=50", Lots(alerts[0]));

        var units = Assert.Single(ReplenishmentAlertRules.Units(Product(mismatch: true)));
        Assert.Equal((ReplenishmentAlertKind.UnitMismatch, ReplenishmentAlertLevel.Info, Pharmacy), (units.Kind, units.Level, units.Site));
        Assert.Empty(ReplenishmentAlertRules.Units(Product()));
    }

    [Fact]
    public void OrdersBySeverityThenKindStockAndName()
    {
        ReplenishmentAlert Alert(ReplenishmentAlertKind kind, ReplenishmentAlertLevel level, string site, string name) =>
            new(kind, level, site, 1, "0001", name, "UN", []);
        var ordered = ReplenishmentAlertRules.Order([
            Alert(ReplenishmentAlertKind.UnlinkedBalance, ReplenishmentAlertLevel.Info, Pharmacy, "AGULHA"),
            Alert(ReplenishmentAlertKind.ExpiresUnused, ReplenishmentAlertLevel.Warning, Hub, "AGULHA"),
            Alert(ReplenishmentAlertKind.FefoOrder, ReplenishmentAlertLevel.Warning, Hub, "AGULHA"),
            Alert(ReplenishmentAlertKind.FefoOrder, ReplenishmentAlertLevel.Warning, Pharmacy, "SERINGA"),
            Alert(ReplenishmentAlertKind.FefoOrder, ReplenishmentAlertLevel.Warning, Pharmacy, "LUVA"),
            Alert(ReplenishmentAlertKind.Expired, ReplenishmentAlertLevel.Critical, Surgical, "SERINGA")]);
        Assert.Equal(["Expired:998:SERINGA", "FefoOrder:997:LUVA", "FefoOrder:997:SERINGA", "FefoOrder:1059:AGULHA",
            "ExpiresUnused:1059:AGULHA", "UnlinkedBalance:997:AGULHA"], ordered.Select(a => $"{a.Kind}:{a.Site}:{a.Name}"));
    }
}
