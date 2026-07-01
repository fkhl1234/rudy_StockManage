namespace StockManagerApp.Models;

public class SettlementSummaryViewModel
{
    public required IReadOnlyList<SummaryLineItem> ActualLines { get; init; }
    public required IReadOnlyList<SummaryLineItem> SystemLines { get; init; }
}
