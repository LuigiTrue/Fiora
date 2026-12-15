using System.Text.Json.Serialization;

namespace Fiora.Models.Analytics;

/// <summary>Fonte do valor unitário na competência em que ele foi definido.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UnitPriceSource>))]
public enum UnitPriceSource { Financial, StockEntries, Manual }
