using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BiteEdit.App.Commands;
using BiteEdit.Core.Processes;

namespace BiteEdit.App.ViewModels;

public sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly ProcessService _processService;
    private ProcessMetadata? _selectedProcess;
    private ProcessAttachment? _attachment;
    private string _searchText = string.Empty;
    private string _statusMessage = "Ready.";
    private bool _isBusy;

    public MainWindowViewModel(ProcessService processService)
    {
        _processService = processService;
        Processes = new ObservableCollection<ProcessMetadata>();
        ProcessView = CollectionViewSource.GetDefaultView(Processes);
        ProcessView.Filter = FilterProcess;

        RefreshProcessesCommand = new AsyncRelayCommand(RefreshProcessesAsync, () => !IsBusy);
        AttachCommand = new AsyncRelayCommand(AttachSelectedProcessAsync, () => CanAttach);
        DetachCommand = new RelayCommand(Detach, () => CanDetach);
    }

    public ObservableCollection<ProcessMetadata> Processes { get; }

    public ICollectionView ProcessView { get; }

    public AsyncRelayCommand RefreshProcessesCommand { get; }

    public AsyncRelayCommand AttachCommand { get; }

    public RelayCommand DetachCommand { get; }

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

    public bool IsAttached => _attachment is not null;

    public bool CanAttach => SelectedProcess is not null && !IsAttached && !IsBusy;

    public bool CanDetach => IsAttached && !IsBusy;

    public string ProcessCountDisplay => $"{ProcessView.Cast<object>().Count()} processes";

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
        StatusMessage = $"Detached from {displayName}.";
    }

    public void Dispose()
    {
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
        RaiseCommandState();
    }

    private void RaiseCommandState()
    {
        RefreshProcessesCommand.RaiseCanExecuteChanged();
        AttachCommand.RaiseCanExecuteChanged();
        DetachCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanAttach));
        OnPropertyChanged(nameof(CanDetach));
    }
}
