namespace StockManagerApp.Models;

public class SettlementLogItem
{
    public int ItemId { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int ActualQuantity { get; set; }
    public int SystemQuantity { get; set; }
}
