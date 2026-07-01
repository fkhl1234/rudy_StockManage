namespace StockManagerApp.Models;

public class AppLogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? RelatedLogId { get; set; }
    public DateTime Timestamp { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public IReadOnlyList<SummaryLineItem> ActualLines { get; set; } = [];
    public IReadOnlyList<SummaryLineItem> SystemLines { get; set; } = [];
    public IReadOnlyList<SettlementLogItem> SettlementItems { get; set; } = [];
}
