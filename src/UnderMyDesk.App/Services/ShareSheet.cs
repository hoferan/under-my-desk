using System.Windows;
using System.Windows.Interop;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;

namespace UnderMyDesk.App.Services;

/// <summary>Opens the Windows share sheet for a window, with a picture to send.</summary>
sealed class ShareSheet(Window window)
{
    DataTransferManager? _manager;
    StorageFile? _file;
    string _title = "";

    /// <summary>
    /// Opens the share sheet with the PNG at <paramref name="path"/>. False, and a line in the log, when Windows
    /// refuses. Windows asks for the picture only after the sheet is open, so the file is looked up first: most
    /// failures then happen here, in time for the caller to fall back.
    /// </summary>
    public async Task<bool> ShowAsync(string path, string title)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            if (_manager is null)
            {
                _manager = DataTransferManagerInterop.GetForWindow(hwnd);
                _manager.DataRequested += OnDataRequested;
            }
            _file = await StorageFile.GetFileFromPathAsync(path);
            _title = title;
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"share sheet failed: {ex}");
            return false;
        }
    }

    void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
    {
        if (_file is not { } file)
            return;
        var data = args.Request.Data;
        data.Properties.Title = _title;
        data.SetStorageItems([file]);
        data.SetBitmap(RandomAccessStreamReference.CreateFromFile(file));
    }
}
