using System.Windows;
using StockManagerApp.Models;

namespace StockManagerApp;

public partial class SettlementResultWindow : Window
{
    public SettlementResultWindow(SettlementSummaryViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
