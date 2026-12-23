using Klip.Native;
using Klip.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Klip;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var instance = new SingleInstance();
        if (!instance.IsFirst)
        {
            instance.ShowRunningInstance();
            return 0;
        }

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(parameters =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new App(instance, args.Contains(StartupService.BackgroundArgument));
            });
            return 0;
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex);
            return 1;
        }
    }

    internal static void ReportStartupFailure(Exception ex)
    {
        Log.Error("Klip could not start", ex);
        const uint error = 0x10;
        _ = NativeMethods.MessageBoxW(0, $"Klip could not start.\n\n{ex.Message}\n\nDetails: {Log.FilePath}", "Klip", error);
    }
}
