using System.Windows;
using BiteEdit.App.ViewModels;
using BiteEdit.Core.Memory;
using BiteEdit.Core.Processes;
using BiteEdit.Core.Scans;
using BiteEdit.Core.Watches;

namespace BiteEdit.App;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        var memoryReader = new MemoryReader();
        var memoryWriter = new MemoryWriter(memoryReader);
        _viewModel = new MainWindowViewModel(
            new ProcessService(),
            new ScanSession(new MemoryMapService(), memoryReader),
            new WatchList(memoryReader, memoryWriter));
        DataContext = _viewModel;
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        await _viewModel.RefreshProcessesAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
