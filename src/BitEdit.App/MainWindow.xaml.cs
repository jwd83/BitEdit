using System.IO;
using System.Windows;
using BitEdit.App.ViewModels;
using BitEdit.Core.Memory;
using BitEdit.Core.Persistence;
using BitEdit.Core.Processes;
using BitEdit.Core.Scans;
using BitEdit.Core.Watches;

namespace BitEdit.App;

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
            new WatchList(memoryReader, memoryWriter),
            new ProjectStore(),
            new SettingsStore(),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "BitEdit",
                "settings.json"));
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
