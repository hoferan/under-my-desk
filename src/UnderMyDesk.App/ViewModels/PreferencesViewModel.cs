using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// The units and appearance segment buttons, shared by Settings and the welcome screen. One flag per button; a
/// button that gets unchecked sets false, which changes nothing.
/// </summary>
public abstract class PreferencesViewModel : ObservableObject
{
    protected abstract UnitPrefs CurrentUnits { get; }

    protected abstract void ApplyUnits(UnitPrefs units);

    protected abstract ThemeMode CurrentTheme { get; }

    protected abstract void ApplyTheme(ThemeMode theme);

    public bool IsSystemTheme
    {
        get => CurrentTheme == ThemeMode.System;
        set => SetTheme(value, ThemeMode.System);
    }

    public bool IsLightTheme
    {
        get => CurrentTheme == ThemeMode.Light;
        set => SetTheme(value, ThemeMode.Light);
    }

    public bool IsDarkTheme
    {
        get => CurrentTheme == ThemeMode.Dark;
        set => SetTheme(value, ThemeMode.Dark);
    }

    void SetTheme(bool on, ThemeMode theme)
    {
        if (on && CurrentTheme != theme)
            ApplyTheme(theme);
    }

    protected void RaiseThemeChanged()
    {
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
    }

    public bool IsKilometres
    {
        get => CurrentUnits.Distance == DistanceUnit.Kilometre;
        set => SetDistance(value, DistanceUnit.Kilometre);
    }

    public bool IsMiles
    {
        get => CurrentUnits.Distance == DistanceUnit.Mile;
        set => SetDistance(value, DistanceUnit.Mile);
    }

    public bool IsKcal
    {
        get => CurrentUnits.Energy == EnergyUnit.Kcal;
        set => SetEnergy(value, EnergyUnit.Kcal);
    }

    public bool IsKilojoules
    {
        get => CurrentUnits.Energy == EnergyUnit.Kilojoule;
        set => SetEnergy(value, EnergyUnit.Kilojoule);
    }

    public bool IsBeers
    {
        get => CurrentUnits.Energy == EnergyUnit.Beer;
        set => SetEnergy(value, EnergyUnit.Beer);
    }

    void SetDistance(bool on, DistanceUnit unit)
    {
        if (on && CurrentUnits.Distance != unit)
            ApplyUnits(CurrentUnits with { Distance = unit });
    }

    void SetEnergy(bool on, EnergyUnit unit)
    {
        if (on && CurrentUnits.Energy != unit)
            ApplyUnits(CurrentUnits with { Energy = unit });
    }

    protected void RaiseUnitsChanged()
    {
        OnPropertyChanged(nameof(IsKilometres));
        OnPropertyChanged(nameof(IsMiles));
        OnPropertyChanged(nameof(IsKcal));
        OnPropertyChanged(nameof(IsKilojoules));
        OnPropertyChanged(nameof(IsBeers));
    }
}
