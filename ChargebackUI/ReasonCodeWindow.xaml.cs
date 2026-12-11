using System.Windows;
using ChargebackCore.Services;

namespace ChargebackUI;

public partial class ReasonCodeWindow : Window
{
    public ReasonCodeWindow()
    {
        InitializeComponent();
        ReasonCodeList.ItemsSource = TransactionSimulator.ReasonCodes;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
