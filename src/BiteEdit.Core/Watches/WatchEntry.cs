using System.ComponentModel;
using BiteEdit.Core.Scans;

namespace BiteEdit.Core.Watches;

public sealed class WatchEntry : INotifyPropertyChanged
{
    private string _label;
    private byte[]? _currentValueBytes;
    private byte[]? _frozenValueBytes;
    private bool _isReadable;
    private bool _isFrozen;
    private int _freezeFailureCount;
    private string _status;

    public WatchEntry(
        string label,
        ulong address,
        ScanValueType valueType,
        byte[]? currentValueBytes = null)
    {
        _label = label;
        Address = address;
        ValueType = valueType;
        _currentValueBytes = currentValueBytes;
        _isReadable = currentValueBytes is not null;
        _status = currentValueBytes is null ? "Pending" : "OK";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Label
    {
        get => _label;
        set
        {
            if (_label == value)
            {
                return;
            }

            _label = value;
            OnPropertyChanged(nameof(Label));
        }
    }

    public ulong Address { get; }

    public ScanValueType ValueType { get; }

    public byte[]? CurrentValueBytes => _currentValueBytes;

    public byte[]? FrozenValueBytes => _frozenValueBytes;

    public int FreezeFailureCount => _freezeFailureCount;

    public bool IsReadable
    {
        get => _isReadable;
        private set
        {
            if (_isReadable == value)
            {
                return;
            }

            _isReadable = value;
            OnPropertyChanged(nameof(IsReadable));
        }
    }

    public bool IsFrozen
    {
        get => _isFrozen;
        set
        {
            if (_isFrozen == value)
            {
                return;
            }

            _isFrozen = value;
            OnPropertyChanged(nameof(IsFrozen));
        }
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value)
            {
                return;
            }

            _status = value;
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(CurrentValueDisplay));
        }
    }

    public string AddressDisplay => $"0x{Address:X16}";

    public string TypeDisplay => ValueType.DisplayName();

    public string CurrentValueDisplay
    {
        get
        {
            if (!IsReadable)
            {
                return Status switch
                {
                    "Detached" => "<detached>",
                    "Pending" => "-",
                    _ => "<unreadable>"
                };
            }

            return _currentValueBytes is null
                ? "-"
                : ValueType.FormatBytes(_currentValueBytes);
        }
    }

    public void UpdateCurrentValue(byte[] bytes)
    {
        _currentValueBytes = bytes;
        OnPropertyChanged(nameof(CurrentValueBytes));
        OnPropertyChanged(nameof(CurrentValueDisplay));
        IsReadable = true;
        Status = IsFrozen ? "Frozen" : "OK";
    }

    public void MarkWritten(byte[] bytes)
    {
        _currentValueBytes = bytes;
        OnPropertyChanged(nameof(CurrentValueBytes));
        OnPropertyChanged(nameof(CurrentValueDisplay));
        IsReadable = true;
        Status = IsFrozen ? "Frozen" : "Written";
    }

    public void MarkWriteFailed(string message)
    {
        Status = message;
    }

    public void MarkUnreadable()
    {
        IsReadable = false;
        Status = "Unreadable";
    }

    public void MarkDetached()
    {
        IsReadable = false;
        Status = "Detached";
    }

    public void SetFrozenValue(byte[] bytes)
    {
        _frozenValueBytes = bytes.ToArray();
        _freezeFailureCount = 0;
        OnPropertyChanged(nameof(FrozenValueBytes));
        OnPropertyChanged(nameof(FreezeFailureCount));
        IsFrozen = true;
        Status = "Frozen";
    }

    public void ClearFrozenValue(string status = "OK")
    {
        _frozenValueBytes = null;
        _freezeFailureCount = 0;
        OnPropertyChanged(nameof(FrozenValueBytes));
        OnPropertyChanged(nameof(FreezeFailureCount));
        IsFrozen = false;
        Status = status;
    }

    public bool RecordFreezeFailure(string message, int failureLimit)
    {
        _freezeFailureCount++;
        OnPropertyChanged(nameof(FreezeFailureCount));

        if (_freezeFailureCount >= failureLimit)
        {
            ClearFrozenValue("Freeze disabled");
            return true;
        }

        Status = $"Freeze failed ({_freezeFailureCount}): {message}";
        return false;
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
