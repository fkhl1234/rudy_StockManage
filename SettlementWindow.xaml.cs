using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using StockManagerApp.Models;

namespace StockManagerApp;

public partial class SettlementWindow : Window
{
    public event EventHandler<IReadOnlyList<SettlementLineItem>>? SettlementConfirmed;

    private readonly IReadOnlyList<InventoryItem> _inventoryItems;
    private readonly ObservableCollection<SettlementLineItem> _saleLines = new();
    private readonly ObservableCollection<InventoryItem> _candidates = new();

    private string _barcodeSearch = string.Empty;
    private string _nameSearch = string.Empty;
    private string _modelSearch = string.Empty;

    public IReadOnlyList<SettlementLineItem> SaleLines => _saleLines;

    public SettlementWindow(IReadOnlyList<InventoryItem> inventoryItems)
    {
        InitializeComponent();

        _inventoryItems = inventoryItems;
        _saleLines.CollectionChanged += SaleLines_CollectionChanged;
        SettlementGrid.ItemsSource = _saleLines;
        CandidateList.ItemsSource = _candidates;
        RefreshCandidates();
    }

    private void SaleLines_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (SettlementLineItem item in e.NewItems)
            {
                item.PropertyChanged += SettlementLine_PropertyChanged;
            }
        }

        if (e.OldItems is not null)
        {
            foreach (SettlementLineItem item in e.OldItems)
            {
                item.PropertyChanged -= SettlementLine_PropertyChanged;
            }
        }
    }

    private void SettlementLine_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettlementLineItem.BarcodeInput)
            or nameof(SettlementLineItem.DisplayNameInput)
            or nameof(SettlementLineItem.ModelNameInput))
        {
            RefreshCandidates();
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _barcodeSearch = BarcodeSearchBox.Text.Trim();
        _nameSearch = NameSearchBox.Text.Trim();
        _modelSearch = ModelSearchBox.Text.Trim();
        RefreshCandidates();
    }

    private void CandidateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CandidateList.SelectedItem is not InventoryItem selectedItem)
        {
            return;
        }

        var existingLine = _saleLines.FirstOrDefault(line =>
            string.Equals(line.BarcodeInput, selectedItem.Barcode, StringComparison.OrdinalIgnoreCase)
            && string.Equals(line.DisplayNameInput, selectedItem.DisplayName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(line.ModelNameInput, selectedItem.ModelName, StringComparison.OrdinalIgnoreCase));

        if (existingLine is not null)
        {
            existingLine.Quantity += 1;
            SettlementGrid.SelectedItem = existingLine;
            CandidateList.SelectedItem = null;
            return;
        }

        _saleLines.Add(new SettlementLineItem
        {
            BarcodeInput = selectedItem.Barcode,
            DisplayNameInput = selectedItem.DisplayName,
            ModelNameInput = selectedItem.ModelName,
            Quantity = 1
        });

        CandidateList.SelectedItem = null;
        SettlementGrid.SelectedIndex = _saleLines.Count - 1;
    }

    private void IncreaseQuantityButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is SettlementLineItem line)
        {
            line.Quantity += 1;
        }
    }

    private void DecreaseQuantityButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is SettlementLineItem line)
        {
            line.Quantity = Math.Max(1, line.Quantity - 1);
        }
    }

    private void RemoveLineButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is SettlementLineItem line)
        {
            _saleLines.Remove(line);
        }
    }

    private void RefreshCandidates()
    {
        _candidates.Clear();

        var keywords = new[] { _barcodeSearch, _nameSearch, _modelSearch }
            .Select(text => text.Trim())
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var matches = _inventoryItems
            .Where(item => keywords.Count == 0 || keywords.All(keyword => MatchesAny(item, keyword)))
            .Take(10);

        foreach (var match in matches)
        {
            _candidates.Add(match);
        }
    }

    private static bool Matches(string value, string keyword)
    {
        return string.IsNullOrWhiteSpace(keyword)
            || value.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesAny(InventoryItem item, string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return true;
        }

        var normalized = keyword.Trim();
        return item.Barcode.Contains(normalized, StringComparison.OrdinalIgnoreCase)
            || item.DisplayName.Contains(normalized, StringComparison.OrdinalIgnoreCase)
            || item.ModelName.Contains(normalized, StringComparison.OrdinalIgnoreCase)
            || item.UpdatedAt.Contains(normalized, StringComparison.OrdinalIgnoreCase)
            || item.Price.ToString(CultureInfo.InvariantCulture).Contains(normalized)
            || item.PriceText.Contains(normalized, StringComparison.OrdinalIgnoreCase);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SettleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_saleLines.Count == 0)
        {
            MessageBox.Show("정산할 품목을 하나 이상 추가해 주세요.", "판매 정산");
            return;
        }

        foreach (var line in _saleLines)
        {
            if (string.IsNullOrWhiteSpace(line.BarcodeInput)
                && string.IsNullOrWhiteSpace(line.DisplayNameInput)
                && string.IsNullOrWhiteSpace(line.ModelNameInput))
            {
                MessageBox.Show("비어 있는 행이 있습니다.", "판매 정산");
                return;
            }

            if (line.Quantity <= 0)
            {
                MessageBox.Show("수량은 1개 이상이어야 합니다.", "판매 정산");
                return;
            }
        }

        SettlementConfirmed?.Invoke(this, _saleLines.ToList());
        Close();
    }
}
