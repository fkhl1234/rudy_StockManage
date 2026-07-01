using System.Windows;
using System.Windows.Controls;
using StockManagerApp.Models;
using StockManagerApp.Services;

namespace StockManagerApp;

public partial class LogViewerWindow : Window
{
    private IReadOnlyList<AppLogEntry> _entries = [];
    private HashSet<Guid> _restoredSourceIds = [];

    public LogViewerWindow()
    {
        InitializeComponent();
        LoadLogs();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        LoadLogs();
    }

    private void LogList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LogList.SelectedItem is not AppLogEntry entry)
        {
            DetailTitle.Text = string.Empty;
            DetailCategory.Text = string.Empty;
            DetailMessage.Text = string.Empty;
            ActualLinesControl.ItemsSource = null;
            SystemLinesControl.ItemsSource = null;
            RestoreButton.IsEnabled = false;
            return;
        }

        DetailTitle.Text = entry.Title;
        DetailCategory.Text = $"{entry.Category} · {entry.Timestamp:yyyy-MM-dd HH:mm:ss}";
        DetailMessage.Text = entry.Message;
        ActualLinesControl.ItemsSource = entry.ActualLines;
        SystemLinesControl.ItemsSource = entry.SystemLines;
        RestoreButton.IsEnabled = CanRestore(entry);
    }

    private void LoadLogs()
    {
        _entries = AppLogService.ReadRecent().Reverse().ToList();
        _restoredSourceIds = _entries
            .Where(entry => entry.Category == "Restore" && entry.RelatedLogId.HasValue)
            .Select(entry => entry.RelatedLogId!.Value)
            .ToHashSet();

        LogList.ItemsSource = _entries;
        if (_entries.Count > 0)
        {
            LogList.SelectedIndex = 0;
        }
    }

    private void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (LogList.SelectedItem is not AppLogEntry entry || !CanRestore(entry))
        {
            return;
        }

        var result = MessageBox.Show(
            "이 정산 로그를 기준으로 재고를 되돌릴까요?\n되돌리면 전산 수량과 실제 수량이 함께 복구됩니다.",
            "정산 복구",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        var itemsToRestore = entry.SettlementItems
            .Where(item => item.ActualQuantity > 0 || item.SystemQuantity > 0)
            .ToList();

        if (itemsToRestore.Count == 0)
        {
            MessageBox.Show("복구할 수 있는 항목 정보가 없는 로그입니다.", "정산 복구");
            return;
        }

        var inventory = InventoryRepository.Load().ToList();
        var missingItems = new List<string>();

        foreach (var restoreItem in itemsToRestore)
        {
            var item = inventory.FirstOrDefault(existing => existing.Id == restoreItem.ItemId);
            if (item is null)
            {
                missingItems.Add($"{restoreItem.DisplayName} ({restoreItem.Barcode})");
                continue;
            }

            item.SystemQuantity += restoreItem.SystemQuantity;
            item.ActualQuantity += restoreItem.ActualQuantity;
            item.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }

        if (missingItems.Count > 0)
        {
            MessageBox.Show(
                "복구할 수 없는 항목이 있습니다.\n- " + string.Join("\n- ", missingItems),
                "정산 복구");
            return;
        }

        InventoryRepository.Save(inventory);
        AppLogService.WriteRestore(
            $"복구: {entry.Title}",
            entry.Id,
            $"{entry.Title} 정산 로그를 복구했습니다.");

        if (Owner is MainWindow mainWindow)
        {
            mainWindow.ReloadInventoryFromStorage();
        }

        MessageBox.Show("정산 복구가 완료되었습니다.", "정산 복구");
        LoadLogs();
    }

    private bool CanRestore(AppLogEntry entry)
    {
        return entry.Category == "Settlement"
            && entry.Id != Guid.Empty
            && entry.SettlementItems.Count > 0
            && !_restoredSourceIds.Contains(entry.Id);
    }
}
