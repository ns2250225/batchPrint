using System.Windows;
using System.Windows.Controls;
using BatchPrint.App.ViewModels;

namespace BatchPrint.App.Views;

public partial class QueueView : UserControl
{
    public QueueView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is QueueViewModel vm) await vm.StartAsync();
    }
}
