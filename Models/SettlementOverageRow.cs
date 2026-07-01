using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace StockManagerApp.Models;

public class SettlementOverageRow : INotifyPropertyChanged
{
    private string _sourceLabel = string.Empty;
    private string _sourceBarcode = string.Empty;
    private string _candidateLabel = string.Empty;
    private string _candidateBarcode = string.Empty;
    private int _shortageQuantity;
    private int _availableQuantity;
    private int _allocateQuantity;
    private int _price;

    public string SourceLabel
    {
        get => _sourceLabel;
        set => SetField(ref _sourceLabel, value);
    }

    public string SourceBarcode
    {
        get => _sourceBarcode;
        set => SetField(ref _sourceBarcode, value);
    }

    public string CandidateLabel
    {
        get => _candidateLabel;
        set => SetField(ref _candidateLabel, value);
    }

    public string CandidateBarcode
    {
        get => _candidateBarcode;
        set => SetField(ref _candidateBarcode, value);
    }

    public int ShortageQuantity
    {
        get => _shortageQuantity;
        set => SetField(ref _shortageQuantity, value);
    }

    public int AvailableQuantity
    {
        get => _availableQuantity;
        set => SetField(ref _availableQuantity, value);
    }

    public int AllocateQuantity
    {
        get => _allocateQuantity;
        set => SetField(ref _allocateQuantity, value);
    }

    public int Price
    {
        get => _price;
        set => SetField(ref _price, value);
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
