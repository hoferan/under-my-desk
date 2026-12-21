using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>One pad in the Settings list. Updated in place, so a rename in progress survives a pad update.</summary>
public sealed partial class PadRowViewModel : ObservableObject
{
    readonly SettingsViewModel _owner;

    [ObservableProperty] string _name = "";
    [ObservableProperty] string _automaticName = "";
    [ObservableProperty] string _details = "";
    [ObservableProperty] bool _isConnected;
    [ObservableProperty] bool _isUnsupported;
    [ObservableProperty] bool _isHighlighted;

    [ObservableProperty] bool _isRenaming;

    /// <summary>Whether the menu offers the console unit: not for a pad whose protocol has fixed units.</summary>
    [ObservableProperty] bool _hasConsoleUnit;

    DistanceUnit _consoleUnit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    string _editName = "";

    internal PadRowViewModel(SettingsViewModel owner, PadEntry pad)
    {
        _owner = owner;
        Address = pad.Address;
        Update(pad, connected: false, unsupported: false);
    }

    public ulong Address { get; }

    public string? CustomName { get; private set; }

    /// <summary>The automatic name shows in the empty rename box.</summary>
    public bool ShowPlaceholder => EditName.Length == 0;

    public string MoreName => $"More options for {Name}";

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(MoreName));

    internal void Update(PadEntry pad, bool connected, bool unsupported)
    {
        CustomName = pad.CustomName;
        Name = pad.DisplayName;
        AutomaticName = pad.AutomaticName;
        Details = string.IsNullOrEmpty(pad.Firmware) ? pad.Details : $"{pad.Details} · firmware {pad.Firmware}";
        IsConnected = connected;
        IsUnsupported = unsupported;
        HasConsoleUnit = pad.PreferredProtocol?.UsesConsoleUnit ?? true;
        if (_consoleUnit != pad.EffectiveConsoleUnit)
        {
            _consoleUnit = pad.EffectiveConsoleUnit;
            OnPropertyChanged(nameof(IsConsoleKm));
            OnPropertyChanged(nameof(IsConsoleMiles));
        }
    }

    /// <summary>The check mark on "Console shows km". Checking it saves km; unchecking it changes nothing.</summary>
    public bool IsConsoleKm
    {
        get => _consoleUnit == DistanceUnit.Kilometre;
        set => PickConsoleUnit(value, DistanceUnit.Kilometre);
    }

    /// <summary>The check mark on "Console shows miles".</summary>
    public bool IsConsoleMiles
    {
        get => _consoleUnit == DistanceUnit.Mile;
        set => PickConsoleUnit(value, DistanceUnit.Mile);
    }

    void PickConsoleUnit(bool pick, DistanceUnit unit)
    {
        if (pick)
            _owner.SetConsoleUnit(this, unit);
        // A click on the checked item unchecks it; telling the menu again puts the check back.
        OnPropertyChanged(nameof(IsConsoleKm));
        OnPropertyChanged(nameof(IsConsoleMiles));
    }

    [RelayCommand]
    void Rename() => _owner.StartRename(this);

    [RelayCommand]
    void CommitRename() => _owner.CommitRename(this);

    [RelayCommand]
    void CancelRename() => _owner.CancelRename(this);

    [RelayCommand]
    void Remove() => _owner.Remove(this);
}
