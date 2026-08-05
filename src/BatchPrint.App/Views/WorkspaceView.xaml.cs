using System.Windows;
using System.Windows.Controls;
using BatchPrint.App.ViewModels;

namespace BatchPrint.App.Views;

public partial class WorkspaceView : UserControl
{
    public WorkspaceView()
    {
        InitializeComponent();
    }

    private WorkspaceViewModel? Vm => DataContext as WorkspaceViewModel;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.InitializeAsync();
    }

    private void PrinterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm == null || sender is not ComboBox cb || cb.SelectedValue is not string name) return;
        Vm.OnSelectedPrinterChanged(name);
        Vm.RaiseSettingsChanged();
    }
}
