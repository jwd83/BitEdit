using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using BitEdit.App.Commands;
using BitEdit.Core.Persistence;
using BitEdit.Core.Processes;
using BitEdit.Core.Scans;
using BitEdit.Core.Watches;
using Microsoft.Win32;

namespace BitEdit.App.ViewModels;

public sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private const int MaxDisplayedScanResults = 10000;

    private readonly ProcessService _processService;
    private readonly ScanSession _scanSession;
    private readonly WatchList _watchList;
    private readonly ProjectStore _projectStore;
    private readonly SettingsStore _settingsStore;
    private readonly string _settingsPath;
    private readonly DispatcherTimer _watchPollingTimer;
    private ProcessMetadata? _selectedProcess;
    private ProcessAttachment? _attachment;
    private ProjectTarget? _loadedProjectTarget;
    private ScanResult? _selectedScanResult;
    private WatchEntry? _selectedWatchEntry;
    private int? _watchTargetProcessId;
    private CancellationTokenSource? _scanCancellationTokenSource;
    private string _searchText = string.Empty;
    private string _scanValueText = "0";
    private string _watchEditValueText = string.Empty;
    private ScanValueType _selectedScanValueType = ScanValueType.Int32;
    private ScanMode _selectedScanMode = ScanMode.Exact;
    private string _scanProgressText = "Attach to a process to scan.";
    private string _statusMessage = "Ready.";
    private bool _progressReportsCandidates;
    private bool _isPollingWatchList;
    private bool _isBusy;
    private bool _isScanning;
    private int _scanResultCount;
    private int _watchPollIntervalMilliseconds = AppSettings.DefaultWatchPollIntervalMilliseconds;

    public MainWindowViewModel(
        ProcessService processService,
        ScanSession scanSession,
        WatchList watchList,
        ProjectStore projectStore,
        SettingsStore settingsStore,
        string settingsPath)
    {
        _processService = processService;
        _scanSession = scanSession;
        _watchList = watchList;
        _projectStore = projectStore;
        _settingsStore = settingsStore;
        _settingsPath = settingsPath;
        _watchPollIntervalMilliseconds =
            _settingsStore.LoadOrDefault(_settingsPath).WatchPollIntervalMilliseconds;
        _watchPollingTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(_watchPollIntervalMilliseconds)
        };
        _watchPollingTimer.Tick += WatchPollingTimerTick;
        Processes = new ObservableCollection<ProcessMetadata>();
        ScanResults = new ObservableCollection<ScanResult>();
        WatchEntries = new ObservableCollection<WatchEntry>();
        WatchEntries.CollectionChanged += WatchEntriesChanged;
        ProcessView = CollectionViewSource.GetDefaultView(Processes);
        ProcessView.Filter = FilterProcess;

        RefreshProcessesCommand = new AsyncRelayCommand(RefreshProcessesAsync, () => !IsBusy && !IsScanning);
        AttachCommand = new AsyncRelayCommand(AttachSelectedProcessAsync, () => CanAttach);
        DetachCommand = new RelayCommand(Detach, () => CanDetach);
        FirstScanCommand = new AsyncRelayCommand(FirstScanAsync, () => CanStartFirstScan);
        NextScanCommand = new AsyncRelayCommand(NextScanAsync, () => CanStartNextScan);
        StopScanCommand = new RelayCommand(StopScan, () => CanStopScan);
        AddSelectedScanResultToWatchCommand = new RelayCommand(
            AddSelectedScanResultToWatch,
            () => CanAddSelectedScanResultToWatch);
        RemoveSelectedWatchEntryCommand = new RelayCommand(
            RemoveSelectedWatchEntry,
            () => CanRemoveSelectedWatchEntry);
        RefreshWatchListCommand = new RelayCommand(
            RefreshWatchListNow,
            () => CanRefreshWatchList);
        WriteWatchValueCommand = new AsyncRelayCommand(
            WriteWatchValueAsync,
            () => CanWriteWatchValue);
        ToggleFreezeWatchEntryCommand = new AsyncRelayCommand(
            ToggleFreezeWatchEntryAsync,
            () => CanToggleFreezeWatchEntry);
        SaveProjectCommand = new RelayCommand(SaveProject, () => !IsBusy && !IsScanning);
        LoadProjectCommand = new RelayCommand(LoadProject, () => !IsBusy && !IsScanning);
        SaveSettingsCommand = new RelayCommand(SaveSettings, () => !IsBusy && !IsScanning);
    }

    public ObservableCollection<ProcessMetadata> Processes { get; }

    public ObservableCollection<ScanResult> ScanResults { get; }

    public ObservableCollection<WatchEntry> WatchEntries { get; }

    public ICollectionView ProcessView { get; }

    public IReadOnlyList<ScanValueType> ScanValueTypes { get; } =
        Enum.GetValues<ScanValueType>();

    public IReadOnlyList<ScanMode> ScanModes { get; } =
        Enum.GetValues<ScanMode>();

    public AsyncRelayCommand RefreshProcessesCommand { get; }

    public AsyncRelayCommand AttachCommand { get; }

    public RelayCommand DetachCommand { get; }

    public AsyncRelayCommand FirstScanCommand { get; }

    public AsyncRelayCommand NextScanCommand { get; }

    public RelayCommand StopScanCommand { get; }

    public RelayCommand AddSelectedScanResultToWatchCommand { get; }

    public RelayCommand RemoveSelectedWatchEntryCommand { get; }

    public RelayCommand RefreshWatchListCommand { get; }

    public AsyncRelayCommand WriteWatchValueCommand { get; }

    public AsyncRelayCommand ToggleFreezeWatchEntryCommand { get; }

    public RelayCommand SaveProjectCommand { get; }

    public RelayCommand LoadProjectCommand { get; }

    public RelayCommand SaveSettingsCommand { get; }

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

    public ScanResult? SelectedScanResult
    {
        get => _selectedScanResult;
        set
        {
            if (SetProperty(ref _selectedScanResult, value))
            {
                RaiseCommandState();
            }
        }
    }

    public WatchEntry? SelectedWatchEntry
    {
        get => _selectedWatchEntry;
        set
        {
            if (ReferenceEquals(_selectedWatchEntry, value))
            {
                return;
            }

            if (_selectedWatchEntry is not null)
            {
                _selectedWatchEntry.PropertyChanged -= SelectedWatchEntryChanged;
            }

            if (SetProperty(ref _selectedWatchEntry, value))
            {
                if (_selectedWatchEntry is not null)
                {
                    _selectedWatchEntry.PropertyChanged += SelectedWatchEntryChanged;
                }

                UpdateWatchEditValueFromSelection();
                OnPropertyChanged(nameof(FreezeButtonText));
                RaiseCommandState();
            }
        }
    }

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

    public ScanMode SelectedScanMode
    {
        get => _selectedScanMode;
        set
        {
            if (SetProperty(ref _selectedScanMode, value))
            {
                OnPropertyChanged(nameof(IsScanValueEnabled));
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

    public string WatchEditValueText
    {
        get => _watchEditValueText;
        set
        {
            if (SetProperty(ref _watchEditValueText, value))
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

    public int WatchPollIntervalMilliseconds
    {
        get => _watchPollIntervalMilliseconds;
        set
        {
            var clamped = Math.Clamp(
                value,
                AppSettings.MinWatchPollIntervalMilliseconds,
                AppSettings.MaxWatchPollIntervalMilliseconds);
            if (SetProperty(ref _watchPollIntervalMilliseconds, clamped))
            {
                _watchPollingTimer.Interval = TimeSpan.FromMilliseconds(clamped);
                RaiseCommandState();
            }
        }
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

    public bool IsScanValueEnabled => SelectedScanMode.RequiresValue();

    public bool CanAttach => SelectedProcess is not null && !IsAttached && !IsBusy && !IsScanning;

    public bool CanDetach => IsAttached && !IsBusy && !IsScanning;

    public bool CanStartFirstScan =>
        IsAttached &&
        !IsBusy &&
        !IsScanning &&
        SelectedScanMode.CanRunAsFirstScan() &&
        (!SelectedScanMode.RequiresValue() || !string.IsNullOrWhiteSpace(ScanValueText));

    public bool CanStartNextScan =>
        IsAttached &&
        !IsBusy &&
        !IsScanning &&
        _scanSession.HasResults &&
        SelectedScanMode.CanRunAsNextScan() &&
        (!SelectedScanMode.RequiresValue() || !string.IsNullOrWhiteSpace(ScanValueText));

    public bool CanStopScan =>
        IsScanning &&
        _scanCancellationTokenSource is not null &&
        !_scanCancellationTokenSource.IsCancellationRequested;

    public bool CanAddSelectedScanResultToWatch =>
        IsAttached &&
        SelectedScanResult is not null &&
        !IsBusy &&
        !IsScanning;

    public bool CanRemoveSelectedWatchEntry =>
        SelectedWatchEntry is not null &&
        !IsScanning;

    public bool CanRefreshWatchList =>
        IsAttached &&
        WatchEntries.Count > 0 &&
        !IsBusy;

    public bool CanWriteWatchValue =>
        IsAttached &&
        SelectedWatchEntry is not null &&
        !IsBusy &&
        !IsScanning &&
        !string.IsNullOrWhiteSpace(WatchEditValueText);

    public bool CanToggleFreezeWatchEntry =>
        IsAttached &&
        SelectedWatchEntry is not null &&
        !IsBusy &&
        !IsScanning;

    public string ProcessCountDisplay => $"{ProcessView.Cast<object>().Count()} processes";

    public string ScanResultCountDisplay => ScanResultCount == ScanResults.Count
        ? $"{ScanResultCount:N0} results"
        : $"{ScanResults.Count:N0} of {ScanResultCount:N0} results shown";

    public string WatchCountDisplay => $"{WatchEntries.Count:N0} watched";

    public string LoadedProjectTargetDisplay =>
        _loadedProjectTarget is null
            ? "No project loaded"
            : $"Saved target: {_loadedProjectTarget.ProcessName ?? "Unknown"} ({_loadedProjectTarget.Architecture})";

    public string FreezeButtonText => SelectedWatchEntry?.IsFrozen == true
        ? "Unfreeze"
        : "Freeze";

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
            SelectLoadedTargetIfAvailable();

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
            ClearWatchEntriesIfTargetChanged(attachment.Target.ProcessId);
            ReplaceAttachment(attachment);
            ClearScanSessionAndResults();
            StartWatchPollingIfNeeded();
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
        ClearScanSessionAndResults();
        StopWatchPolling();
        MarkWatchEntriesDetached();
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
        ClearScanSessionAndResults();
        _progressReportsCandidates = false;
        ScanProgressText = "Preparing scan...";
        StatusMessage = SelectedScanMode == ScanMode.Unknown
            ? $"Recording unknown {SelectedScanValueType} values..."
            : $"Scanning for {SelectedScanValueType} value {ScanValueText}...";

        try
        {
            var progress = new Progress<ScanProgress>(UpdateScanProgress);
            var valueType = SelectedScanValueType;
            var scanMode = SelectedScanMode;
            var valueText = ScanValueText;
            var scanResult = await Task.Run(
                () => _scanSession.FirstScan(
                    attachment,
                    scanMode,
                    valueType,
                    valueText,
                    progress,
                    cancellationTokenSource.Token),
                cancellationTokenSource.Token);

            ShowScanResults(scanResult);
            var cappedText = scanResult.ResultLimitReached
                ? " Result cap reached."
                : string.Empty;
            ScanProgressText = $"Completed: {scanResult.Results.Count:N0} results.{cappedText}";
            StatusMessage = $"Scan complete: {scanResult.Results.Count:N0} results.{cappedText}";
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

    public async Task NextScanAsync()
    {
        if (_attachment is null)
        {
            return;
        }

        var attachment = _attachment;
        using var cancellationTokenSource = new CancellationTokenSource();
        _scanCancellationTokenSource = cancellationTokenSource;
        IsScanning = true;
        ClearDisplayedScanResults();
        _progressReportsCandidates = true;
        ScanProgressText = "Preparing follow-up scan...";
        StatusMessage = $"Narrowing results with {SelectedScanMode.DisplayName()}...";

        try
        {
            var progress = new Progress<ScanProgress>(UpdateScanProgress);
            var scanMode = SelectedScanMode;
            var valueText = ScanValueText;
            var scanResult = await Task.Run(
                () => _scanSession.NextScan(
                    attachment,
                    scanMode,
                    valueText,
                    progress,
                    cancellationTokenSource.Token),
                cancellationTokenSource.Token);

            ShowScanResults(scanResult);
            ScanProgressText = $"Completed: {scanResult.Results.Count:N0} results remain.";
            StatusMessage = $"Follow-up scan complete: {scanResult.Results.Count:N0} results remain.";
        }
        catch (OperationCanceledException)
        {
            ShowScanResults(new ScanRunResult(_scanSession.Results, false));
            ScanProgressText = "Follow-up scan canceled.";
            StatusMessage = "Follow-up scan canceled.";
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            ShowScanResults(new ScanRunResult(_scanSession.Results, false));
            ScanProgressText = "Invalid scan value.";
            StatusMessage = $"Invalid scan value: {ex.Message}";
        }
        catch (Exception ex)
        {
            ShowScanResults(new ScanRunResult(_scanSession.Results, false));
            ScanProgressText = "Follow-up scan failed.";
            StatusMessage = $"Follow-up scan failed: {ex.Message}";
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
        SaveSettings();
        StopWatchPolling();
        ReplaceAttachment(null);
    }

    private void AddSelectedScanResultToWatch()
    {
        if (SelectedScanResult is null || _attachment is null)
        {
            return;
        }

        var existingEntry = WatchEntries.FirstOrDefault(entry =>
            entry.Address == SelectedScanResult.Address &&
            entry.ValueType == SelectedScanResult.ValueType);

        if (existingEntry is not null)
        {
            SelectedWatchEntry = existingEntry;
            StatusMessage = $"{existingEntry.AddressDisplay} is already watched.";
            return;
        }

        _watchTargetProcessId = _attachment.Target.ProcessId;
        var watchEntry = _watchList.CreateEntry(SelectedScanResult);
        WatchEntries.Add(watchEntry);
        SelectedWatchEntry = watchEntry;
        _watchList.RefreshEntry(_attachment.Handle, watchEntry);
        StartWatchPollingIfNeeded();
        StatusMessage = $"Added {watchEntry.AddressDisplay} to the watch list.";
    }

    private void RemoveSelectedWatchEntry()
    {
        if (SelectedWatchEntry is null)
        {
            return;
        }

        var removedEntry = SelectedWatchEntry;
        var selectedIndex = WatchEntries.IndexOf(removedEntry);
        WatchEntries.Remove(removedEntry);
        SelectedWatchEntry = selectedIndex >= 0 && selectedIndex < WatchEntries.Count
            ? WatchEntries[selectedIndex]
            : WatchEntries.LastOrDefault();
        StatusMessage = $"Removed {removedEntry.AddressDisplay} from the watch list.";

        if (WatchEntries.Count == 0)
        {
            _watchTargetProcessId = null;
            StopWatchPolling();
        }
    }

    private void RefreshWatchListNow()
    {
        if (RefreshWatchList())
        {
            StatusMessage = $"Refreshed {WatchEntries.Count:N0} watched addresses.";
        }
    }

    private async Task WriteWatchValueAsync()
    {
        if (SelectedWatchEntry is null)
        {
            return;
        }

        var entry = SelectedWatchEntry;
        var valueText = WatchEditValueText;
        var wasPolling = _watchPollingTimer.IsEnabled;
        StopWatchPolling();
        IsBusy = true;
        StatusMessage = $"Writing {entry.TypeDisplay} value to {entry.AddressDisplay}...";

        try
        {
            var attachment = await EnsureWriteAttachmentAsync();
            var result = _watchList.WriteValue(attachment.Handle, entry, valueText);
            if (result.Succeeded)
            {
                UpdateWatchEditValueFromSelection();
                StatusMessage = $"Write verified at {entry.AddressDisplay}.";
                return;
            }

            StatusMessage = result.Message;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            entry.MarkWriteFailed("Invalid value");
            StatusMessage = $"Invalid value: {ex.Message}";
        }
        catch (Exception ex)
        {
            entry.MarkWriteFailed("Write failed");
            StatusMessage = $"Write failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            if (wasPolling || WatchEntries.Count > 0)
            {
                StartWatchPollingIfNeeded();
            }
        }
    }

    private async Task ToggleFreezeWatchEntryAsync()
    {
        if (SelectedWatchEntry is null)
        {
            return;
        }

        var entry = SelectedWatchEntry;
        if (entry.IsFrozen)
        {
            _watchList.DisableFreeze(entry);
            OnPropertyChanged(nameof(FreezeButtonText));
            StatusMessage = $"Unfroze {entry.AddressDisplay}.";
            return;
        }

        var wasPolling = _watchPollingTimer.IsEnabled;
        StopWatchPolling();
        IsBusy = true;
        StatusMessage = $"Freezing {entry.AddressDisplay}...";

        try
        {
            var attachment = await EnsureWriteAttachmentAsync();
            var result = _watchList.EnableFreeze(attachment.Handle, entry);
            OnPropertyChanged(nameof(FreezeButtonText));

            if (result.Succeeded)
            {
                UpdateWatchEditValueFromSelection();
                StatusMessage = $"Frozen {entry.AddressDisplay}.";
                return;
            }

            StatusMessage = result.Message;
        }
        catch (Exception ex)
        {
            entry.MarkWriteFailed("Freeze failed");
            StatusMessage = $"Freeze failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            if (wasPolling || WatchEntries.Count > 0)
            {
                StartWatchPollingIfNeeded();
            }
        }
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
        NextScanCommand.RaiseCanExecuteChanged();
        StopScanCommand.RaiseCanExecuteChanged();
        AddSelectedScanResultToWatchCommand.RaiseCanExecuteChanged();
        RemoveSelectedWatchEntryCommand.RaiseCanExecuteChanged();
        RefreshWatchListCommand.RaiseCanExecuteChanged();
        WriteWatchValueCommand.RaiseCanExecuteChanged();
        ToggleFreezeWatchEntryCommand.RaiseCanExecuteChanged();
        SaveProjectCommand.RaiseCanExecuteChanged();
        LoadProjectCommand.RaiseCanExecuteChanged();
        SaveSettingsCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanAttach));
        OnPropertyChanged(nameof(CanDetach));
        OnPropertyChanged(nameof(CanStartFirstScan));
        OnPropertyChanged(nameof(CanStartNextScan));
        OnPropertyChanged(nameof(CanStopScan));
        OnPropertyChanged(nameof(CanAddSelectedScanResultToWatch));
        OnPropertyChanged(nameof(CanRemoveSelectedWatchEntry));
        OnPropertyChanged(nameof(CanRefreshWatchList));
        OnPropertyChanged(nameof(CanWriteWatchValue));
        OnPropertyChanged(nameof(CanToggleFreezeWatchEntry));
    }

    private void UpdateScanProgress(ScanProgress progress)
    {
        ScanResultCount = progress.MatchesFound;
        if (_progressReportsCandidates)
        {
            ScanProgressText =
                $"Checked {progress.RegionsScanned:N0}/{progress.TotalRegions:N0} candidates, " +
                $"{progress.MatchesFound:N0} matches.";
            return;
        }

        ScanProgressText =
            $"Scanned {progress.RegionsScanned:N0}/{progress.TotalRegions:N0} regions, " +
            $"{progress.BytesScanned / (1024d * 1024d):N1} MB, " +
            $"{progress.MatchesFound:N0} matches.";
    }

    private void ShowScanResults(ScanRunResult scanResult)
    {
        ScanResults.Clear();
        ScanResultCount = scanResult.Results.Count;
        foreach (var result in scanResult.Results.Take(MaxDisplayedScanResults))
        {
            ScanResults.Add(result);
        }

        OnPropertyChanged(nameof(ScanResultCountDisplay));
        RaiseCommandState();
    }

    private void SaveProject()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save BitEdit Project",
            Filter = "BitEdit project (*.bitedit.json)|*.bitedit.json|JSON files (*.json)|*.json|All files (*.*)|*.*",
            DefaultExt = ".bitedit.json",
            AddExtension = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var project = BitEditProject.Create(
                AttachedProcess ?? SelectedProcess,
                CurrentSettings,
                WatchEntries);
            _projectStore.Save(dialog.FileName, project);
            StatusMessage = $"Saved {WatchEntries.Count:N0} watch entries.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save failed: {ex.Message}";
        }
    }

    private void LoadProject()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Load BitEdit Project",
            Filter = "BitEdit project (*.bitedit.json)|*.bitedit.json|JSON files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var project = _projectStore.Load(dialog.FileName);
            ApplySettings(project.Settings);
            WatchEntries.Clear();
            foreach (var snapshot in project.WatchEntries)
            {
                WatchEntries.Add(snapshot.ToWatchEntry());
            }

            _loadedProjectTarget = project.Target;
            _watchTargetProcessId = null;
            SelectedWatchEntry = WatchEntries.FirstOrDefault();
            foreach (var watchEntry in WatchEntries)
            {
                watchEntry.MarkDetached();
            }

            SelectLoadedTargetIfAvailable();
            OnPropertyChanged(nameof(LoadedProjectTargetDisplay));
            StatusMessage = $"Loaded {WatchEntries.Count:N0} watch entries. Select and attach to a matching running process.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Load failed: {ex.Message}";
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(_settingsPath, CurrentSettings);
            StatusMessage = "Settings saved.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Settings save failed: {ex.Message}";
        }
    }

    private void WatchEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(WatchCountDisplay));
        RaiseCommandState();
        StartWatchPollingIfNeeded();
    }

    private void SelectedWatchEntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WatchEntry.IsFrozen))
        {
            OnPropertyChanged(nameof(FreezeButtonText));
        }

        if (e.PropertyName is nameof(WatchEntry.CurrentValueBytes) &&
            string.IsNullOrWhiteSpace(WatchEditValueText))
        {
            UpdateWatchEditValueFromSelection();
        }
    }

    private void WatchPollingTimerTick(object? sender, EventArgs e)
    {
        RefreshWatchList();
    }

    private bool RefreshWatchList()
    {
        if (_isPollingWatchList)
        {
            return false;
        }

        if (_attachment is null)
        {
            StopWatchPolling();
            MarkWatchEntriesDetached();
            return false;
        }

        if (WatchEntries.Count == 0)
        {
            StopWatchPolling();
            return false;
        }

        _isPollingWatchList = true;
        try
        {
            if (WatchEntries.Any(entry => entry.IsFrozen) && !_attachment.CanWrite)
            {
                foreach (var frozenEntry in WatchEntries.Where(entry => entry.IsFrozen))
                {
                    frozenEntry.ClearFrozenValue("Write access required");
                }
            }

            _watchList.Refresh(_attachment.Handle, WatchEntries);
            return true;
        }
        catch (ObjectDisposedException)
        {
            StopWatchPolling();
            MarkWatchEntriesDetached();
            return false;
        }
        finally
        {
            _isPollingWatchList = false;
        }
    }

    private void StartWatchPollingIfNeeded()
    {
        if (_attachment is not null &&
            WatchEntries.Count > 0 &&
            !_watchPollingTimer.IsEnabled)
        {
            _watchPollingTimer.Start();
        }
    }

    private AppSettings CurrentSettings => new()
    {
        WatchPollIntervalMilliseconds = WatchPollIntervalMilliseconds
    };

    private void ApplySettings(AppSettings settings)
    {
        WatchPollIntervalMilliseconds = settings.Normalize().WatchPollIntervalMilliseconds;
    }

    private void SelectLoadedTargetIfAvailable()
    {
        if (_loadedProjectTarget is null)
        {
            return;
        }

        var target = _loadedProjectTarget;
        SelectedProcess = Processes.FirstOrDefault(process =>
            string.Equals(process.Name, target.ProcessName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(process.Path, target.Path, StringComparison.OrdinalIgnoreCase)) ??
            Processes.FirstOrDefault(process =>
                string.Equals(process.Name, target.ProcessName, StringComparison.OrdinalIgnoreCase));
    }

    private void StopWatchPolling()
    {
        if (_watchPollingTimer.IsEnabled)
        {
            _watchPollingTimer.Stop();
        }
    }

    private void MarkWatchEntriesDetached()
    {
        foreach (var watchEntry in WatchEntries)
        {
            if (watchEntry.IsFrozen)
            {
                watchEntry.ClearFrozenValue("Detached");
            }

            watchEntry.MarkDetached();
        }
    }

    private async Task<ProcessAttachment> EnsureWriteAttachmentAsync()
    {
        var attachment = _attachment;
        if (attachment is null)
        {
            throw new InvalidOperationException("Attach to a process before writing.");
        }

        if (attachment.CanWrite)
        {
            return attachment;
        }

        var writeAttachment = await Task.Run(() => _processService.AttachForReadWrite(attachment.Target));
        ReplaceAttachment(writeAttachment);
        StatusMessage = $"Write access enabled for {writeAttachment.Target.DisplayName}.";
        return writeAttachment;
    }

    private void UpdateWatchEditValueFromSelection()
    {
        WatchEditValueText = SelectedWatchEntry?.CurrentValueBytes is null
            ? string.Empty
            : SelectedWatchEntry.ValueType.FormatBytes(SelectedWatchEntry.CurrentValueBytes);
    }

    private void ClearWatchEntriesIfTargetChanged(int processId)
    {
        if (_watchTargetProcessId is null || _watchTargetProcessId == processId)
        {
            return;
        }

        WatchEntries.Clear();
        SelectedWatchEntry = null;
        _watchTargetProcessId = null;
    }

    private void ClearScanSessionAndResults()
    {
        _scanSession.Clear();
        ClearDisplayedScanResults();
    }

    private void ClearDisplayedScanResults()
    {
        ScanResults.Clear();
        SelectedScanResult = null;
        ScanResultCount = 0;
        OnPropertyChanged(nameof(ScanResultCountDisplay));
        RaiseCommandState();
    }
}
