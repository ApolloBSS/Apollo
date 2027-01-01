using System;
using System.Threading;
using System.Windows;

// Windows' egne filer hentes kun fra Windows-mappen, så en falsk dll ved siden af Apollo aldrig bliver brugt.
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace BssOverlay;

public static class Program
{
    [STAThread]
    public static void Main(string[] args) { Crash.Watch(); Run(args); }

    // For sig selv, så også en fejl i det, der hentes før første linje, bliver fanget.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Run(string[] args)
    {

        var mutex = new Mutex(true, "BssOverlay.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Apollo (or the old BSS-Overlay) is already open. Check your taskbar.", "Apollo");
            mutex.Dispose(); return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var settings = Settings.Load();
        var profiles = ProfileStore.Load(settings);
        var reader = new BuffReader();
        var overlay = new Overlay(settings, reader);
        var menu = new MenuWindow(settings, overlay, reader, profiles);
        if (settings.AskHive || !settings.HivePicked) menu.AskHive();
        app.MainWindow = menu;
        menu.Show();
        overlay.Refresh();
        if (Environment.ProcessPath is { } file && !Settings.TestMode) { _ = Updater.Clean(file); if (settings.LookForUpdates) _ = menu.LookForUpdate(false); }
        app.Run();
        settings.Save(); profiles.Save(settings); reader.Dispose(); mutex.Dispose();
        // Den nye udgave åbnes først nu, hvor alt er gemt, og Apollo ikke længere regnes for åben.
        if (Updater.Restart && Environment.ProcessPath is { } exe && Updater.Finish(exe) is { } wrong) MessageBox.Show(wrong, "Apollo");
    }
}
