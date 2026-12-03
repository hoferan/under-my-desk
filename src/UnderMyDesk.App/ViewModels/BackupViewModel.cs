using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Data;

namespace UnderMyDesk.App.ViewModels;

/// <summary>Back up and Restore under Settings > Data.</summary>
public sealed partial class BackupViewModel : ObservableObject
{
    internal const string BackupFailed = "Couldn't save the backup. Check that you can write to that folder.";
    internal const string RestoreFailed = "Couldn't restore the backup, so your walks and settings are unchanged.";

    readonly string _dbPath;
    readonly string _settingsPath;
    readonly Func<string, string?> _pickSaveFile;
    readonly Func<string?> _pickBackup;
    readonly Func<string, Task> _restoreAndRestart;
    readonly Func<DateTimeOffset> _now;
    string? _chosen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBackupMessage))]
    string _backupMessage = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBackupError))]
    string _backupError = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRestoreError))]
    string _restoreError = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming))]
    string _confirmText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackUpCommand), nameof(ChooseRestoreCommand), nameof(ConfirmRestoreCommand))]
    bool _isBusy;

    /// <param name="pickSaveFile">Asks where to save, given the default file name; null when cancelled.</param>
    /// <param name="pickBackup">Asks for a backup file; null when cancelled.</param>
    /// <param name="restoreAndRestart">Stops tracking, restores the file and restarts the app.</param>
    /// <param name="restoreError">Shown under Restore, after a restart from a restore that failed.</param>
    public BackupViewModel(string dbPath, string settingsPath, Func<string, string?> pickSaveFile,
        Func<string?> pickBackup, Func<string, Task> restoreAndRestart, Func<DateTimeOffset>? now = null,
        string? restoreError = null)
    {
        _dbPath = dbPath;
        _settingsPath = settingsPath;
        _pickSaveFile = pickSaveFile;
        _pickBackup = pickBackup;
        _restoreAndRestart = restoreAndRestart;
        _now = now ?? (() => DateTimeOffset.Now);
        _restoreError = restoreError ?? "";
    }

    public bool HasBackupMessage => BackupMessage.Length > 0;
    public bool HasBackupError => BackupError.Length > 0;
    public bool HasRestoreError => RestoreError.Length > 0;
    public bool IsConfirming => ConfirmText.Length > 0;

    bool IsIdle() => !IsBusy;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    async Task BackUp()
    {
        Clear();
        var now = _now();
        if (_pickSaveFile(DataBackup.DefaultFileName(DateOnly.FromDateTime(now.LocalDateTime))) is not { } path)
            return;
        IsBusy = true;
        try
        {
            await Task.Run(() => DataBackup.Create(_dbPath, _settingsPath, path, now));
            Log.Write("backup saved");
            BackupMessage = $"Saved {Path.GetFileName(path)}.";
        }
        catch (Exception ex)
        {
            Log.Write($"backup failed: {ex}");
            BackupError = BackupFailed;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    void ChooseRestore()
    {
        Clear();
        if (_pickBackup() is not { } path)
            return;
        try
        {
            var info = DataBackup.Inspect(path);
            _chosen = path;
            ConfirmText = $"This replaces all walks and settings on this PC with the backup from " +
                $"{Fmt.Date(DateOnly.FromDateTime(info.CreatedAt.DateTime))}. Continue?";
        }
        catch (BackupException ex)
        {
            Log.Write($"backup refused: {ex.Message} {ex.InnerException?.Message}");
            RestoreError = ex.Message;
        }
        catch (Exception ex)
        {
            Log.Write($"reading the backup failed: {ex}");
            RestoreError = DataBackup.Unreadable;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    async Task ConfirmRestore()
    {
        if (_chosen is not { } path)
            return;
        IsBusy = true;
        try
        {
            await _restoreAndRestart(path);
        }
        catch (Exception ex)
        {
            Log.Write($"restore failed: {ex}");
            RestoreError = RestoreFailed;
            ConfirmText = "";
            IsBusy = false;
        }
    }

    [RelayCommand]
    void CancelRestore() => Clear();

    void Clear()
    {
        _chosen = null;
        ConfirmText = "";
        BackupMessage = "";
        BackupError = "";
        RestoreError = "";
    }
}
