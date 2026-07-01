using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Xml.Linq;
using StockManagerApp.Models;
using StockManagerApp.Services;

namespace StockManagerApp;

public partial class MainWindow : Window
{
    private static readonly XNamespace SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelationshipMl = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace DocumentRelationshipMl = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private readonly ObservableCollection<InventoryItem> _items;
    private readonly ICollectionView _inventoryView;
    private string _activeSortProperty = nameof(InventoryItem.UpdatedAt);
    private ListSortDirection _activeSortDirection = ListSortDirection.Descending;

    public MainWindow()
    {
        InitializeComponent();

        _items = InventoryRepository.Load();
        _inventoryView = CollectionViewSource.GetDefaultView(_items);
        _inventoryView.Filter = FilterInventoryItem;

        ApplySorting();
        UpdateSortVisuals();
        InventoryList.ItemsSource = _inventoryView;
        RefreshCount();
        UpdateSearchGuideVisibility();
    }

    private bool FilterInventoryItem(object item)
    {
        if (item is not InventoryItem inventoryItem)
        {
            return false;
        }

        var keyword = SearchBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return true;
        }

        var needle = keyword.ToLowerInvariant();
        return inventoryItem.Barcode.ToLowerInvariant().Contains(needle)
            || inventoryItem.DisplayName.ToLowerInvariant().Contains(needle)
            || inventoryItem.ModelName.ToLowerInvariant().Contains(needle)
            || inventoryItem.UpdatedAt.ToLowerInvariant().Contains(needle)
            || inventoryItem.Price.ToString(CultureInfo.InvariantCulture).Contains(needle)
            || inventoryItem.PriceText.ToLowerInvariant().Contains(needle);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateSearchGuideVisibility();
        RefreshInventoryView();
    }

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e) => SearchGuideText.Visibility = Visibility.Collapsed;

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e) => UpdateSearchGuideVisibility();

    private void SortButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string propertyName)
        {
            return;
        }

        if (_activeSortProperty != propertyName)
        {
            _activeSortProperty = propertyName;
            _activeSortDirection = ListSortDirection.Ascending;
        }
        else
        {
            _activeSortDirection = _activeSortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        }

        ApplySorting();
        UpdateSortVisuals();
        RefreshCount();
    }

    private void InventoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InventoryList.SelectedItem is not InventoryItem selectedItem)
        {
            return;
        }

        var dialog = new EditItemWindow(selectedItem) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            InventoryRepository.Upsert(selectedItem);
            AppLogService.Write("Inventory", $"수정: {selectedItem.DisplayName} ({selectedItem.Barcode})");
            RefreshInventoryView();
        }

        InventoryList.SelectedItem = null;
    }

    private void FloatingActionButton_Click(object sender, RoutedEventArgs e)
    {
        ActionMenuPopup.IsOpen = !ActionMenuPopup.IsOpen;
    }

    private void AddItemButton_Click(object sender, RoutedEventArgs e)
    {
        ActionMenuPopup.IsOpen = false;

        var newItem = new InventoryItem
        {
            UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
        };

        var dialog = new EditItemWindow(newItem) { Owner = this, Title = "품목 추가" };
        if (dialog.ShowDialog() == true)
        {
            _items.Add(newItem);
            InventoryRepository.Upsert(newItem);
            AppLogService.Write("Inventory", $"추가: {newItem.DisplayName} ({newItem.Barcode})");
            RefreshInventoryView();
        }
    }

    private void DeleteItemButton_Click(object sender, RoutedEventArgs e)
    {
        ActionMenuPopup.IsOpen = false;

        if (InventoryList.SelectedItem is not InventoryItem selectedItem)
        {
            MessageBox.Show("삭제할 품목을 먼저 선택해 주세요.", "품목 삭제");
            return;
        }

        var result = MessageBox.Show(
            $"'{selectedItem.DisplayName}' 품목을 삭제할까요?",
            "품목 삭제",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        InventoryRepository.Delete(selectedItem.Id);
        AppLogService.Write("Inventory", $"삭제: {selectedItem.DisplayName} ({selectedItem.Barcode})");
        _items.Remove(selectedItem);
        RefreshInventoryView();
    }

    private void SettlementButton_Click(object sender, RoutedEventArgs e)
    {
        ActionMenuPopup.IsOpen = false;

        var window = new SettlementWindow(_items.ToList()) { Owner = this };
        window.SettlementConfirmed += (_, saleLines) => ProcessSettlement(saleLines);
        window.Show();
    }

    private void ProcessSettlement(IReadOnlyList<SettlementLineItem> saleLines)
    {
        var requestedLines = saleLines
            .Where(line => (line.HasBarcodeInput || line.HasDisplayNameInput || line.HasModelNameInput) && line.Quantity > 0)
            .Select(line => new
            {
                BarcodeInput = line.BarcodeInput.Trim(),
                DisplayNameInput = line.DisplayNameInput.Trim(),
                ModelNameInput = line.ModelNameInput.Trim(),
                Quantity = line.Quantity
            })
            .ToList();

        if (requestedLines.Count == 0)
        {
            MessageBox.Show("정산할 품목을 하나 이상 입력해 주세요.", "판매 정산");
            return;
        }

        var missingItems = new List<string>();
        var conflictItems = new List<string>();
        var salePlans = new List<SettlementRequestPlan>();

        foreach (var requestedLine in requestedLines)
        {
            var inventoryItem = FindInventoryItem(requestedLine.BarcodeInput, requestedLine.DisplayNameInput, requestedLine.ModelNameInput, out var conflictMessage);
            if (inventoryItem is null)
            {
                if (!string.IsNullOrWhiteSpace(conflictMessage))
                {
                    conflictItems.Add(conflictMessage);
                    continue;
                }

                var lookupLabel = string.Join(" / ", new[] { requestedLine.BarcodeInput, requestedLine.DisplayNameInput, requestedLine.ModelNameInput }.Where(text => !string.IsNullOrWhiteSpace(text)));
                missingItems.Add(lookupLabel);
                continue;
            }

            salePlans.Add(new SettlementRequestPlan(inventoryItem, requestedLine.Quantity));
        }

        if (missingItems.Count > 0 || conflictItems.Count > 0)
        {
            var message = new StringBuilder();
            if (missingItems.Count > 0)
            {
                message.AppendLine("찾을 수 없는 품목:");
                foreach (var missing in missingItems)
                {
                    message.AppendLine($"- {missing}");
                }
            }

            if (conflictItems.Count > 0)
            {
                if (message.Length > 0)
                {
                    message.AppendLine();
                }

                message.AppendLine("입력 충돌:");
                foreach (var item in conflictItems)
                {
                    message.AppendLine($"- {item}");
                }
            }

            MessageBox.Show(message.ToString(), "판매 정산");
            return;
        }

        salePlans = salePlans
            .GroupBy(plan => plan.Item.Id)
            .Select(group => new SettlementRequestPlan(group.First().Item, group.Sum(plan => plan.RequestedQuantity)))
            .ToList();

        var shortagePlans = salePlans
            .Where(plan => plan.ShortageQuantity > 0)
            .ToList();

        List<SettlementOverageRow> overageRows = [];
        if (shortagePlans.Count > 0)
        {
            overageRows = BuildOverageRows(shortagePlans);
            if (overageRows.Count > 0)
            {
                var overageDialog = new SettlementOverageWindow(overageRows) { Owner = this };
                if (overageDialog.ShowDialog() != true)
                {
                    return;
                }

                overageRows = overageDialog.AdjustmentRows.ToList();
            }
        }

        var plannedDeductions = new Dictionary<int, int>();
        var actualLines = new List<SummaryLineItem>();
        var systemLines = new List<SummaryLineItem>();

        var shortageAllocatedByBarcode = overageRows
            .Where(row => row.AllocateQuantity > 0)
            .GroupBy(row => row.SourceBarcode)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.AllocateQuantity));

        foreach (var plan in salePlans)
        {
            shortageAllocatedByBarcode.TryGetValue(plan.Item.Barcode, out var allocatedShortage);
            var systemDeduction = Math.Max(plan.RequestedQuantity - allocatedShortage, 0);

            actualLines.Add(new SummaryLineItem
            {
                Text = $"[실제 {plan.Item.DisplayName} 판매 {plan.RequestedQuantity:N0}개]"
            });
            AddDeduction(plannedDeductions, plan.Item.Id, systemDeduction);

            systemLines.Add(new SummaryLineItem
            {
                Text = $"[전산 {plan.Item.DisplayName} 반영]"
            });

            systemLines.Add(new SummaryLineItem
            {
                Text = $"  - {plan.Item.DisplayName} {systemDeduction:N0}개 차감"
            });

            if (allocatedShortage > 0)
            {
                systemLines.Add(new SummaryLineItem
                {
                    Text = $"  - {plan.Item.DisplayName} {allocatedShortage:N0}개 대체 차감",
                    IsDanger = true
                });
            }
        }

        foreach (var row in overageRows.Where(row => row.AllocateQuantity > 0))
        {
            var substituteItem = _items.FirstOrDefault(item => item.Barcode == row.CandidateBarcode);
            if (substituteItem is null)
            {
                continue;
            }

            AddDeduction(plannedDeductions, substituteItem.Id, row.AllocateQuantity);
        }

        var salePlanIds = salePlans.Select(plan => plan.Item.Id).ToHashSet();
        var settlementItems = plannedDeductions
            .Select(pair =>
            {
                var item = _items.First(existing => existing.Id == pair.Key);
                return new SettlementLogItem
                {
                    ItemId = item.Id,
                    Barcode = item.Barcode,
                    DisplayName = item.DisplayName,
                    SystemQuantity = pair.Value,
                    ActualQuantity = salePlanIds.Contains(item.Id)
                        ? salePlans.First(plan => plan.Item.Id == item.Id).RequestedQuantity
                        : 0
                };
            })
            .ToList();

        foreach (var plan in salePlans)
        {
            var deduction = plannedDeductions.TryGetValue(plan.Item.Id, out var quantity) ? quantity : 0;
            plan.Item.SystemQuantity -= deduction;
            plan.Item.ActualQuantity -= deduction;
            plan.Item.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            InventoryRepository.Upsert(plan.Item);
        }

        var appliedQuantity = salePlans.Sum(plan => plan.RequestedQuantity);
        var soldAmount = salePlans.Sum(plan => plan.RequestedQuantity * plan.Item.Price);

        RefreshInventoryView();

        var resultWindow = new SettlementResultWindow(new SettlementSummaryViewModel
        {
            ActualLines = actualLines,
            SystemLines = systemLines
        })
        {
            Owner = this
        };
        resultWindow.ShowDialog();

        AppLogService.WriteSettlement(
            $"판매 {appliedQuantity:N0}개 / 금액 {soldAmount:N0}원",
            actualLines,
            systemLines,
            settlementItems);

        MessageBox.Show(
            $"정산 완료: {appliedQuantity:N0}개\n판매 금액: {soldAmount:N0}원",
            "판매 정산");
    }

    private void ViewLogsButton_Click(object sender, RoutedEventArgs e)
    {
        ActionMenuPopup.IsOpen = false;
        var window = new LogViewerWindow { Owner = this };
        window.ShowDialog();
    }

    public void ReloadInventoryFromStorage()
    {
        _items.Clear();
        foreach (var item in InventoryRepository.Load())
        {
            _items.Add(item);
        }

        RefreshInventoryView();
    }

    private List<SettlementOverageRow> BuildOverageRows(IEnumerable<SettlementRequestPlan> shortagePlans)
    {
        var rows = new List<SettlementOverageRow>();

        foreach (var plan in shortagePlans)
        {
            var candidates = _items
                .Where(item => item.Id != plan.Item.Id
                    && item.Price == plan.Item.Price
                    && item.SystemQuantity > 0)
                .OrderByDescending(item => item.SystemQuantity)
                .ThenBy(item => item.DisplayName)
                .ToList();

            foreach (var candidate in candidates)
            {
                rows.Add(new SettlementOverageRow
                {
                    SourceLabel = $"{plan.Item.DisplayName} ({plan.Item.Barcode})",
                    SourceBarcode = plan.Item.Barcode,
                    CandidateLabel = $"{candidate.DisplayName} ({candidate.Barcode})",
                    CandidateBarcode = candidate.Barcode,
                    ShortageQuantity = plan.ShortageQuantity,
                    AvailableQuantity = candidate.SystemQuantity,
                    Price = candidate.Price,
                    AllocateQuantity = 0
                });
            }
        }

        return rows;
    }

    private static void AddDeduction(Dictionary<int, int> deductions, int itemId, int quantity)
    {
        if (quantity <= 0)
        {
            return;
        }

        deductions.TryGetValue(itemId, out var existingQuantity);
        deductions[itemId] = existingQuantity + quantity;
    }

    private void ImportExcelButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Excel 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv",
            Title = "재고 파일 불러오기"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _items.Clear();

        if (Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            LoadFromCsv(dialog.FileName);
        }
        else
        {
            LoadFromXlsx(dialog.FileName);
        }

        InventoryRepository.Save(_items);
        AppLogService.Write("Import", $"가져오기: {Path.GetFileName(dialog.FileName)} / {_items.Count:N0}개");
        RefreshInventoryView();
    }

    private void ExportExcelButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv",
            FileName = $"inventory-{DateTime.Now:yyyyMMdd-HHmm}.xlsx",
            Title = "재고 파일 내보내기"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            SaveAsCsv(dialog.FileName);
        }
        else
        {
            SaveAsXlsx(dialog.FileName);
        }

        AppLogService.Write("Export", $"내보내기: {Path.GetFileName(dialog.FileName)} / {_items.Count:N0}개");
    }

    private void LoadFromCsv(string fileName)
    {
        var lines = File.ReadAllLines(fileName, new UTF8Encoding(true));
        if (lines.Length == 0)
        {
            return;
        }

        var headerMap = BuildColumnMap(ParseCsvLine(lines[0]));
        foreach (var line in lines.Skip(1))
        {
            var columns = ParseCsvLine(line);
            if (columns.Count == 0)
            {
                continue;
            }

            _items.Add(new InventoryItem
            {
                Barcode = GetCsvColumn(columns, headerMap, "바코드 번호", "Barcode"),
                DisplayName = GetCsvColumn(columns, headerMap, "이름", "DisplayName"),
                ModelName = GetCsvColumn(columns, headerMap, "모델명", "ModelName"),
                Price = int.TryParse(GetCsvColumn(columns, headerMap, "가격", "Price"), out var price) ? price : 0,
                SystemQuantity = int.TryParse(GetCsvColumn(columns, headerMap, "전산 수량", "SystemQuantity"), out var systemQuantity) ? systemQuantity : 0,
                ActualQuantity = int.TryParse(GetCsvColumn(columns, headerMap, "실제 수량", "ActualQuantity"), out var actualQuantity) ? actualQuantity : 0,
                UpdatedAt = GetCsvColumn(columns, headerMap, "수정일", "UpdatedAt")
            });
        }
    }

    private void SaveAsCsv(string fileName)
    {
        var lines = new List<string> { "바코드 번호,이름,모델명,가격,전산 수량,실제 수량,수정일" };
        lines.AddRange(_items.Select(item => string.Join(',', EscapeCsv(item.Barcode), EscapeCsv(item.DisplayName), EscapeCsv(item.ModelName), item.Price.ToString(CultureInfo.InvariantCulture), item.SystemQuantity.ToString(CultureInfo.InvariantCulture), item.ActualQuantity.ToString(CultureInfo.InvariantCulture), EscapeCsv(item.UpdatedAt))));
        File.WriteAllLines(fileName, lines, new UTF8Encoding(true));
    }

    private void LoadFromXlsx(string fileName)
    {
        using var archive = ZipFile.OpenRead(fileName);
        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        if (sheet is null)
        {
            return;
        }

        var sharedStrings = ReadSharedStrings(archive);
        using var stream = sheet.Open();
        var document = XDocument.Load(stream);
        var rows = document.Descendants(SpreadsheetMl + "row").ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var headerMap = BuildColumnMap(ReadXlsxRow(rows[0], sharedStrings));

        foreach (var row in rows.Skip(1))
        {
            var values = ReadXlsxRow(row, sharedStrings);
            if (values.Count == 0)
            {
                continue;
            }

            _items.Add(new InventoryItem
            {
                Barcode = GetMappedColumn(values, headerMap, "바코드 번호", "Barcode"),
                DisplayName = GetMappedColumn(values, headerMap, "이름", "DisplayName"),
                ModelName = GetMappedColumn(values, headerMap, "모델명", "ModelName"),
                Price = int.TryParse(GetMappedColumn(values, headerMap, "가격", "Price"), out var price) ? price : 0,
                SystemQuantity = int.TryParse(GetMappedColumn(values, headerMap, "전산 수량", "SystemQuantity"), out var systemQuantity) ? systemQuantity : 0,
                ActualQuantity = int.TryParse(GetMappedColumn(values, headerMap, "실제 수량", "ActualQuantity"), out var actualQuantity) ? actualQuantity : 0,
                UpdatedAt = GetMappedColumn(values, headerMap, "수정일", "UpdatedAt")
            });
        }
    }

    private static IReadOnlyList<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        using var stream = entry.Open();
        var document = XDocument.Load(stream);
        return document
            .Descendants(SpreadsheetMl + "si")
            .Select(sharedString =>
            {
                var text = sharedString.Descendants(SpreadsheetMl + "t").Select(node => node.Value).Aggregate(new StringBuilder(), (builder, part) => builder.Append(part)).ToString();
                return text;
            })
            .ToList();
    }

    private static IReadOnlyList<string> ReadXlsxRow(XElement row, IReadOnlyList<string> sharedStrings)
    {
        var cells = row.Elements(SpreadsheetMl + "c").ToList();
        var values = new List<string>();

        foreach (var cell in cells)
        {
            values.Add(ReadXlsxCell(cell, sharedStrings));
        }

        return values;
    }

    private static string ReadXlsxCell(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        var value = cell.Element(SpreadsheetMl + "v")?.Value ?? string.Empty;
        var cellType = cell.Attribute("t")?.Value;
        return cellType switch
        {
            "inlineStr" => cell.Element(SpreadsheetMl + "is")?.Element(SpreadsheetMl + "t")?.Value ?? string.Empty,
            "s" when int.TryParse(value, out var index) && index >= 0 && index < sharedStrings.Count => sharedStrings[index],
            _ => value
        };
    }

    private void SaveAsXlsx(string fileName)
    {
        using var archive = ZipFile.Open(fileName, ZipArchiveMode.Create);
        AddTextEntry(archive, "[Content_Types].xml", GetContentTypesXml());
        AddTextEntry(archive, "_rels/.rels", GetRootRelsXml());
        AddTextEntry(archive, "xl/workbook.xml", GetWorkbookXml());
        AddTextEntry(archive, "xl/_rels/workbook.xml.rels", GetWorkbookRelsXml());
        AddTextEntry(archive, "xl/worksheets/sheet1.xml", GetSheetXml());
    }

    private string GetContentTypesXml() =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>";

    private string GetRootRelsXml() =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"{RelationshipMl}\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>";

    private string GetWorkbookXml() =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"{SpreadsheetMl}\" xmlns:r=\"{DocumentRelationshipMl}\"><sheets><sheet name=\"재고\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";

    private string GetWorkbookRelsXml() =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"{RelationshipMl}\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>";

    private string GetSheetXml()
    {
        var headers = new[] { "바코드 번호", "이름", "모델명", "가격", "전산 수량", "실제 수량", "수정일" };
        var rows = new List<string> { BuildSheetRow(1, headers) };
        var rowIndex = 2;

        foreach (var item in _items)
        {
            rows.Add(BuildSheetRow(rowIndex, [item.Barcode, item.DisplayName, item.ModelName, item.Price.ToString(CultureInfo.InvariantCulture), item.SystemQuantity.ToString(CultureInfo.InvariantCulture), item.ActualQuantity.ToString(CultureInfo.InvariantCulture), item.UpdatedAt]));
            rowIndex++;
        }

        return $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"{SpreadsheetMl}\" xmlns:r=\"{DocumentRelationshipMl}\"><sheetData>{string.Join(string.Empty, rows)}</sheetData></worksheet>";
    }

    private static string BuildSheetRow(int rowIndex, IReadOnlyList<string> values)
    {
        var cells = new List<string>();
        for (var i = 0; i < values.Count; i++)
        {
            var cellReference = $"{GetColumnName(i + 1)}{rowIndex}";
            cells.Add($"<c r=\"{cellReference}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(values[i])}</t></is></c>");
        }

        return $"<row r=\"{rowIndex}\">{string.Join(string.Empty, cells)}</row>";
    }

    private static string GetColumnName(int index)
    {
        var dividend = index;
        var columnName = string.Empty;
        while (dividend > 0)
        {
            var modulo = (dividend - 1) % 26;
            columnName = Convert.ToChar(65 + modulo) + columnName;
            dividend = (dividend - modulo) / 26;
        }

        return columnName;
    }

    private static void AddTextEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string EscapeCsv(string value)
        => value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;

    private static List<string> ParseCsvLine(string line)
    {
        var columns = new List<string>();
        var builder = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    builder.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (character == ',' && !inQuotes)
            {
                columns.Add(builder.ToString());
                builder.Clear();
            }
            else
            {
                builder.Append(character);
            }
        }

        columns.Add(builder.ToString());
        return columns;
    }

    private static Dictionary<string, int> BuildColumnMap(IReadOnlyList<string> headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < headerRow.Count; index++)
        {
            var header = headerRow[index].Trim();
            if (!string.IsNullOrWhiteSpace(header) && !map.ContainsKey(header))
            {
                map[header] = index;
            }
        }

        return map;
    }

    private static string GetMappedColumn(IReadOnlyList<string> columns, IReadOnlyDictionary<string, int> headerMap, params string[] aliases)
    {
        foreach (var alias in aliases)
        {
            if (headerMap.TryGetValue(alias, out var index) && index < columns.Count)
            {
                return columns[index].Trim();
            }
        }

        return string.Empty;
    }

    private static string GetCsvColumn(IReadOnlyList<string> columns, IReadOnlyDictionary<string, int> headerMap, params string[] aliases)
        => GetMappedColumn(columns, headerMap, aliases);

    private void ApplySorting()
    {
        _inventoryView.SortDescriptions.Clear();
        _inventoryView.SortDescriptions.Add(new SortDescription(_activeSortProperty, _activeSortDirection));
    }

    private void UpdateSortVisuals()
    {
        SetSortLabel(NameSortText, nameof(InventoryItem.DisplayName), "이름");
        SetSortLabel(BarcodeModelSortText, nameof(InventoryItem.Barcode), "바코드");
        SetSortLabel(PriceSortText, nameof(InventoryItem.Price), "가격");
        SetSortLabel(SystemQtySortText, nameof(InventoryItem.SystemQuantity), "전산");
        SetSortLabel(ActualQtySortText, nameof(InventoryItem.ActualQuantity), "실제");
        SetSortLabel(UpdatedAtSortText, nameof(InventoryItem.UpdatedAt), "수정일");
    }

    private void SetSortLabel(TextBlock textBlock, string propertyName, string label)
    {
        var isActive = _activeSortProperty == propertyName;
        var arrow = isActive
            ? (_activeSortDirection == ListSortDirection.Ascending ? "▲" : "▼")
            : "△";

        textBlock.Text = $"{label} {arrow}";
    }

    private void RefreshInventoryView()
    {
        _inventoryView.Refresh();
        RefreshCount();
    }

    private void UpdateSearchGuideVisibility()
    {
        SearchGuideText.Visibility = string.IsNullOrWhiteSpace(SearchBox.Text) && !SearchBox.IsFocused
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void RefreshCount()
    {
        CountText.Text = $"총 품목 : {_inventoryView.Cast<object>().Count():N0}개";
    }

    private InventoryItem? FindInventoryItem(string barcodeInput, string displayNameInput, string modelNameInput, out string? conflictMessage)
    {
        conflictMessage = null;

        var normalizedBarcode = barcodeInput.Trim();
        var normalizedDisplayName = displayNameInput.Trim();
        var normalizedModelName = modelNameInput.Trim();
        if (string.IsNullOrWhiteSpace(normalizedBarcode) && string.IsNullOrWhiteSpace(normalizedDisplayName) && string.IsNullOrWhiteSpace(normalizedModelName))
        {
            return null;
        }

        var barcodeMatches = string.IsNullOrWhiteSpace(normalizedBarcode)
            ? _items.ToList()
            : _items.Where(item => item.Barcode.Contains(normalizedBarcode, StringComparison.OrdinalIgnoreCase)).ToList();

        var nameMatches = string.IsNullOrWhiteSpace(normalizedDisplayName)
            ? _items.ToList()
            : _items.Where(item => item.DisplayName.Contains(normalizedDisplayName, StringComparison.OrdinalIgnoreCase)).ToList();

        var modelMatches = string.IsNullOrWhiteSpace(normalizedModelName)
            ? _items.ToList()
            : _items.Where(item => item.ModelName.Contains(normalizedModelName, StringComparison.OrdinalIgnoreCase)).ToList();

        var matches = barcodeMatches.Intersect(nameMatches).Intersect(modelMatches).ToList();
        if (matches.Count == 1)
        {
            return matches[0];
        }

        if (matches.Count > 1)
        {
            conflictMessage = $"입력값에 여러 품목이 매칭됩니다: {normalizedBarcode} / {normalizedDisplayName}";
        }
        else if (!string.IsNullOrWhiteSpace(normalizedBarcode) || !string.IsNullOrWhiteSpace(normalizedDisplayName) || !string.IsNullOrWhiteSpace(normalizedModelName))
        {
            conflictMessage = $"입력값이 서로 다른 품목을 가리킵니다: {string.Join(" / ", new[] { normalizedBarcode, normalizedDisplayName, normalizedModelName }.Where(text => !string.IsNullOrWhiteSpace(text)))}";
        }

        return null;
    }

    private sealed record SettlementRequestPlan(InventoryItem Item, int RequestedQuantity)
    {
        public int DirectDeduction => Math.Min(RequestedQuantity, Item.SystemQuantity);

        public int ShortageQuantity => RequestedQuantity - DirectDeduction;
    }
}
