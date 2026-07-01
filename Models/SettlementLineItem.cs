using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace StockManagerApp.Models;

public class SettlementLineItem : INotifyPropertyChanged
{
    private string _barcodeInput = string.Empty;
    private string _displayNameInput = string.Empty;
    private string _modelNameInput = string.Empty;
    private int _quantity = 1;

    public string BarcodeInput
    {
        get => _barcodeInput;
        set => SetField(ref _barcodeInput, value);
    }

    public string DisplayNameInput
    {
        get => _displayNameInput;
        set => SetField(ref _displayNameInput, value);
    }

    public string ModelNameInput
    {
        get => _modelNameInput;
        set => SetField(ref _modelNameInput, value);
    }

    public bool HasBarcodeInput => !string.IsNullOrWhiteSpace(BarcodeInput);

    public bool HasDisplayNameInput => !string.IsNullOrWhiteSpace(DisplayNameInput);

    public bool HasModelNameInput => !string.IsNullOrWhiteSpace(ModelNameInput);

    public int Quantity
    {
        get => _quantity;
        set => SetField(ref _quantity, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
