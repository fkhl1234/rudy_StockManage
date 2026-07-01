using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace StockManagerApp.Models;

public class InventoryItem : INotifyPropertyChanged
{
    private int _id;
    private string _barcode = string.Empty;
    private string _displayName = string.Empty;
    private string _modelName = string.Empty;
    private int _price;
    private int _systemQuantity;
    private int _actualQuantity;
    private string _updatedAt = string.Empty;

    public int Id
    {
        get => _id;
        set => SetField(ref _id, value);
    }

    public string Barcode
    {
        get => _barcode;
        set => SetField(ref _barcode, value);
    }

    public string DisplayName
    {
        get => _displayName;
        set => SetField(ref _displayName, value);
    }

    public string ModelName
    {
        get => _modelName;
        set => SetField(ref _modelName, value);
    }

    public int Price
    {
        get => _price;
        set
        {
            if (SetField(ref _price, value))
            {
                OnPropertyChanged(nameof(PriceText));
            }
        }
    }

    public string PriceText => $"{Price:N0}\uC6D0";

    public int SystemQuantity
    {
        get => _systemQuantity;
        set => SetField(ref _systemQuantity, value);
    }

    public int ActualQuantity
    {
        get => _actualQuantity;
        set => SetField(ref _actualQuantity, value);
    }

    public string UpdatedAt
    {
        get => _updatedAt;
        set => SetField(ref _updatedAt, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
