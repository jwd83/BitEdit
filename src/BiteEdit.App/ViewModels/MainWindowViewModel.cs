using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BiteEdit.App.Commands;
using BiteEdit.Core.Processes;
using BiteEdit.Core.Scans;

namespace BiteEdit.App.ViewModels;

public sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private const int MaxDisplayedScanResults = 10000;

    private readonly ProcessService _processService;
    private readonly ExactScanService _scanService;
    private ProcessMetadata? _selectedProcess;
    private ProcessAttachment? _attachment;
    private CancellationTokenSource? _scanCancellationTokenSource;
    private string _searchText = string.Empty;
    private string _scanValueText = "0";
    private ScanValueType _selectedScanValueType = ScanValueType.Int32;
    private string _scanProgressText = "Attach to a process to scan.";
    private string _statusMessage = "Ready.";
    private bool _isBusy;
    private bool _isScanning;
    private int _scanResultCount;

    public MainWindowViewModel(
        ProcessService processService,
        ExactScanService scanService)
    {
        _processService = processService;
        _scanService = scanService;
        Processes = new ObservableCollection<ProcessMetadata>();
        ScanResults = new ObservableCollection<ScanResult>();
        ProcessView = CollectionViewSource.GetDefaultView(Processes);
        ProcessView.Filter = FilterProcess;

        RefreshProcessesCommand = new AsyncRelayCommand(RefreshProcessesAsync, () => !IsBusy && !IsScanning);
        AttachCommand = new AsyncRelayCommand(AttachSelectedProcessAsync, () => CanAttach);
        DetachCommand = new RelayCommand(Detach, () => CanDetach);
        FirstScanCommand = new AsyncRelayCommand(FirstScanAsync, () => CanStartScan);
        StopScanCommand = new RelayCommand(StopScan, () => CanStopScan);
    }

    public ObservableCollection<ProcessMetadata> Processes { get; }

    public ObservableCollection<ScanResult> ScanResults { get; }

    public ICollectionView ProcessView { get; }

    public IReadOnlyList<ScanValueType> ScanValueTypes { get; } =
        Enum.GetValues<ScanValueType>();

    public AsyncRelayCommand RefreshProcessesCommand { get; }

    public AsyncRelayCommand AttachCommand { get; }

    public RelayCommand DetachCommand { get; }

    public AsyncRelayCommand FirstScanCommand { get; }

    public RelayCommand StopScanCommand { get; }

    public ProcessMetadata? SelectedProcess
    {
        get => _selectedProcess;
        set
        {
            if (SetProperty(ref _selectedProcess, value))
            {
                RaiseCommandState();
                OnPropertyChanged(nameof(SelectedProcessPath));
                OnPropertyChanged(nameof(SelectedProcessArchitecture));
                OnPropertyChanged(nameof(SelectedProcessStatus));
            }
        }
    }

    public ProcessMetadata? AttachedProcess => _attachment?.Target;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ProcessView.Refresh();
                OnPropertyChanged(nameof(ProcessCountDisplay));
            }
        }
    }

    public ScanValueType SelectedScanValueType
    {
        get => _selectedScanValueType;
        set
        {
            if (SetProperty(ref _selectedScanValueType, value))
            {
                RaiseCommandState();
            }
        }
    }

    public string ScanValueText
    {
        get => _scanValueText;
        set
        {
            if (SetProperty(ref _scanValueText, value))
            {
                RaiseCommandState();
            }
        }
    }

    public string ScanProgressText
    {
        get => _scanProgressText;
        private set => SetProperty(ref _scanProgressText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseCommandState();
            }
        }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                OnPropertyChanged(nameof(IsScanPanelEnabled));
                RaiseCommandState();
            }
        }
    }

    public bool IsAttached => _attachment is not null;

    public bool IsScanPanelEnabled => IsAttached;

    public bool CanAttach => SelectedProcess is not null && !IsAttached && !IsBusy && !IsScanning;

    public bool CanDetach => IsAttached && !IsBusy && !IsScanning;

    public bool CanStartScan =>
        IsAttached &&
        !IsBusy &&
        !IsScanning &&
        !string.IsNullOrWhiteSpace(ScanValueText);

    public bool CanStopScan =>
        IsScanning &&
        _scanCancellationTokenSource is not null &&
        !_scanCancellationTokenSource.IsCancellationRequested;

    public string ProcessCountDisplay => $"{ProcessView.Cast<object>().Count()} processes";

    public string ScanResultCountDisplay => ScanResultCount == ScanResults.Count
        ? $"{ScanResultCount:N0} results"
        : $"{ScanResults.Count:N0} of {ScanResultCount:N0} results shown";

    public int ScanResultCount
    {
        get => _scanResultCount;
        private set
        {
            if (SetProperty(ref _scanResultCount, value))
            {
                OnPropertyChanged(nameof(ScanResultCountDisplay));
            }
        }
    }

    public string SelectedProcessPath => SelectedProcess?.PathDisplay ?? "None";

    public string SelectedProcessArchitecture => SelectedProcess?.ArchitectureDisplay ?? "Unknown";

    public string SelectedProcessStatus => SelectedProcess?.QueryStatusDisplay ?? "No process selected";

    public async Task RefreshProcessesAsync()
    {
        IsBusy = true;
        StatusMessage = "Refreshing processes...";

        try
        {
            var selectedProcessId = SelectedProcess?.ProcessId;
            var processes = await Task.Run(_processService.ListProcesses);

            Processes.Clear();
            foreach (var process in processes)
            {
                Processes.Add(process);
            }

            ProcessView.Refresh();
            SelectedProcess = selectedProcessId is null
                ? Processes.FirstOrDefault()
                : Processes.FirstOrDefault(process => process.ProcessId == selectedProcessId.Value) ??
                    Processes.FirstOrDefault();

            OnPropertyChanged(nameof(ProcessCountDisplay));
            StatusMessage = $"Loaded {Processes.Count} processes.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Process refresh failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task AttachSelectedProcessAsync()
    {
        if (SelectedProcess is null)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = $"Attaching to {SelectedProcess.DisplayName}...";

        try
        {
            var process = SelectedProcess;
            var attachment = await Task.Run(() => _processService.AttachForRead(process));
            ReplaceAttachment(attachment);
            ClearScanResults();
            ScanProgressText = "Ready to scan.";
            StatusMessage = $"Attached read-only to {attachment.Target.DisplayName}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Attach failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Detach()
    {
        if (_attachment is null)
        {
            return;
        }

        var displayName = _attachment.Target.DisplayName;
        ReplaceAttachment(null);
        ClearScanResults();
        ScanProgressText = "Attach to a process to scan.";
        StatusMessage = $"Detached from {displayName}.";
    }

    public async Task FirstScanAsync()
    {
        if (_attachment is null)
        {
            return;
        }

        var attachment = _attachment;
        using var cancellationTokenSource = new CancellationTokenSource();
        _scanCancellationTokenSource = cancellationTokenSource;
        IsScanning = true;
        ClearScanResults();
        ScanProgressText = "Preparing scan...";
        StatusMessage = $"Scanning for {SelectedScanValueType} value {ScanValueText}...";

        try
        {
            var progress = new Progress<ScanProgress>(UpdateScanProgress);
            var valueType = SelectedScanValueType;
            var valueText = ScanValueText;
            var results = await Task.Run(
                () => _scanService.Scan(
                    attachment,
                    valueType,
                    valueText,
                    progress,
                    cancellationTokenSource.Token),
                cancellationTokenSource.Token);

            ScanResultCount = results.Count;
            foreach (var result in results.Take(MaxDisplayedScanResults))
            {
                ScanResults.Add(result);
            }

            OnPropertyChanged(nameof(ScanResultCountDisplay));
            ScanProgressText = $"Completed: {results.Count:N0} matches.";
            StatusMessage = $"Scan complete: {results.Count:N0} matches.";
        }
        catch (OperationCanceledException)
        {
            ScanProgressText = "Scan canceled.";
            StatusMessage = "Scan canceled.";
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            ScanProgressText = "Invalid scan value.";
            StatusMessage = $"Invalid scan value: {ex.Message}";
        }
        catch (Exception ex)
        {
            ScanProgressText = "Scan failed.";
            StatusMessage = $"Scan failed: {ex.Message}";
        }
        finally
        {
            if (_scanCancellationTokenSource == cancellationTokenSource)
            {
                _scanCancellationTokenSource = null;
            }

            IsScanning = false;
        }
    }

    public void StopScan()
    {
        if (_scanCancellationTokenSource is null)
        {
            return;
        }

        _scanCancellationTokenSource.Cancel();
        RaiseCommandState();
        StatusMessage = "Stopping scan...";
    }

    public void Dispose()
    {
        _scanCancellationTokenSource?.Cancel();
        _scanCancellationTokenSource = null;
        ReplaceAttachment(null);
    }

    private bool FilterProcess(object item)
    {
        if (item is not ProcessMetadata process)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return process.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
            process.ProcessId.ToString().Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
            (process.Path?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void ReplaceAttachment(ProcessAttachment? attachment)
    {
        _attachment?.Dispose();
        _attachment = attachment;
        OnPropertyChanged(nameof(AttachedProcess));
        OnPropertyChanged(nameof(IsAttached));
        OnPropertyChanged(nameof(IsScanPanelEnabled));
        RaiseCommandState();
    }

    private void RaiseCommandState()
    {
        RefreshProcessesCommand.RaiseCanExecuteChanged();
        AttachCommand.RaiseCanExecuteChanged();
        DetachCommand.RaiseCanExecuteChanged();
        FirstScanCommand.RaiseCanExecuteChanged();
        StopScanCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanAttach));
        OnPropertyChanged(nameof(CanDetach));
        OnPropertyChanged(nameof(CanStartScan));
        OnPropertyChanged(nameof(CanStopScan));
    }

    private void UpdateScanProgress(ScanProgress progress)
    {
        ScanResultCount = progress.MatchesFound;
        ScanProgressText =
            $"Scanned {progress.RegionsScanned:N0}/{progress.TotalRegions:N0} regions, " +
            $"{progress.BytesScanned / (1024d * 1024d):N1} MB, " +
            $"{progress.MatchesFound:N0} matches.";
    }

    private void ClearScanResults()
    {
        ScanResults.Clear();
        ScanResultCount = 0;
        OnPropertyChanged(nameof(ScanResultCountDisplay));
    }
}
