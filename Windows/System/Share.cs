using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace NotchHub;

/// The Windows share sheet, which includes sending to nearby devices.
static class Share
{
    [ComImport, Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow(IntPtr window, ref Guid id);
        void ShowShareUIForWindow(IntPtr window);
    }

    private static DataTransferManager? manager;   // keeps the callback alive while the sheet is open

    public static bool Files(IntPtr window, List<string> paths)
    {
        try
        {
            var interop = DataTransferManager.As<IDataTransferManagerInterop>();
            var id = new Guid("A5CAEE9B-8708-49D1-8D36-67D25A8DA00C");
            manager = WinRT.MarshalInterface<DataTransferManager>.FromAbi(interop.GetForWindow(window, ref id));
            async void Give(DataTransferManager m, DataRequestedEventArgs e)
            {
                m.DataRequested -= Give;
                var wait = e.Request.GetDeferral();
                try
                {
                    var items = new List<IStorageItem>();
                    foreach (var p in paths)
                        items.Add(Directory.Exists(p) ? await StorageFolder.GetFolderFromPathAsync(p) : await StorageFile.GetFileFromPathAsync(p));
                    e.Request.Data.Properties.Title = "NotchHub";
                    e.Request.Data.SetStorageItems(items);
                }
                catch (Exception x) { Log.Write(x); e.Request.FailWithDisplayText("Faylni ochib bo'lmadi"); }
                finally { wait.Complete(); }
            }
            manager.DataRequested += Give;
            interop.ShowShareUIForWindow(window);
            return true;
        }
        catch (Exception e) { Log.Write(e); return false; }
    }
}
