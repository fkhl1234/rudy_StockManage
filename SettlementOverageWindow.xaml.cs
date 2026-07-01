using System.Collections.ObjectModel;
using System.Windows;
using StockManagerApp.Models;

namespace StockManagerApp;

public partial class SettlementOverageWindow : Window
{
    private readonly ObservableCollection<SettlementOverageRow> _rows;

    public IReadOnlyList<SettlementOverageRow> AdjustmentRows => _rows;

    public SettlementOverageWindow(IEnumerable<SettlementOverageRow> rows)
    {
        InitializeComponent();
        _rows = new ObservableCollection<SettlementOverageRow>(rows);
        AdjustmentGrid.ItemsSource = _rows;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Any(row => row.AllocateQuantity < 0))
        {
            MessageBox.Show("차감 수량은 0 이상이어야 합니다.", "초과 차감 조정");
            return;
        }

        var grouped = _rows.GroupBy(row => new { row.SourceBarcode, row.SourceLabel });
        foreach (var group in grouped)
        {
            var total = group.Sum(row => row.AllocateQuantity);
            var shortage = group.First().ShortageQuantity;
            if (total > shortage)
            {
                MessageBox.Show($"{group.Key.SourceLabel}의 대체 차감 수량이 부족분을 초과합니다.", "초과 차감 조정");
                return;
            }
        }

        DialogResult = true;
        Close();
    }
}
