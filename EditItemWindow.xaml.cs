using System.Windows;
using StockManagerApp.Models;

namespace StockManagerApp;

public partial class EditItemWindow : Window
{
    private readonly InventoryItem _item;

    public EditItemWindow(InventoryItem item)
    {
        InitializeComponent();
        _item = item;

        NameBox.Text = item.DisplayName;
        ModelBox.Text = item.ModelName;
        BarcodeBox.Text = item.Barcode;
        PriceBox.Text = item.Price.ToString();
        SystemQtyBox.Text = item.SystemQuantity.ToString();
        ActualQtyBox.Text = item.ActualQuantity.ToString();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PriceBox.Text.Trim(), out var parsedPrice))
        {
            MessageBox.Show("Price must be a number.", "Check Input");
            return;
        }

        if (!int.TryParse(SystemQtyBox.Text.Trim(), out var parsedSystemQuantity))
        {
            MessageBox.Show("System quantity must be a number.", "Check Input");
            return;
        }

        if (!int.TryParse(ActualQtyBox.Text.Trim(), out var parsedActualQuantity))
        {
            MessageBox.Show("Actual quantity must be a number.", "Check Input");
            return;
        }

        _item.DisplayName = NameBox.Text.Trim();
        _item.ModelName = ModelBox.Text.Trim();
        _item.Barcode = BarcodeBox.Text.Trim();
        _item.Price = parsedPrice;
        _item.SystemQuantity = parsedSystemQuantity;
        _item.ActualQuantity = parsedActualQuantity;
        _item.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

        DialogResult = true;
        Close();
    }
}
