using System.Windows;
using BatchPrint.App.ViewModels;

namespace BatchPrint.App.Views;

public partial class HomeView : System.Windows.Controls.UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not HomeViewModel vm) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            await vm.ImportAndOpenAsync(paths);
        }
    }
}
