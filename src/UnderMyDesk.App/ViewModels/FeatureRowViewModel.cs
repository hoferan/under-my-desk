using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Features;

namespace UnderMyDesk.App.ViewModels;

/// <summary>One experimental feature in Settings: its switch, its stage and the link to the feedback form.</summary>
public sealed partial class FeatureRowViewModel : ObservableObject
{
    readonly Features _features;
    readonly Action<string> _open;

    /// <summary>Tests pass <paramref name="open"/>, so no browser starts.</summary>
    public FeatureRowViewModel(FeatureFlag flag, Features features, Action<string>? open = null)
    {
        Flag = flag;
        _features = features;
        _open = open ?? Shell.Open;
        ShareFeedbackCommand = new RelayCommand(() => _open(AppInfo.FeedbackUrl(Flag)));
    }

    public FeatureFlag Flag { get; }

    public string Title => Flag.Title;

    public string Description => Flag.Description;

    public string StageText => Flag.Stage == FeatureStage.InDevelopment ? "In development" : "Experimental";

    /// <summary>On through its own switch or through "all".</summary>
    public bool IsOn
    {
        get => _features.All || _features.IsSwitchedOn(Flag.Id);
        set => _features.Set(Flag.Id, value);
    }

    /// <summary>The switch is locked while "all" decides.</summary>
    public bool IsEnabled => !_features.All;

    public ICommand ShareFeedbackCommand { get; }

    /// <summary>Reads both switches again, after "all" or this feature changed.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(IsEnabled));
    }
}
