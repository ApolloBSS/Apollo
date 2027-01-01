using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BssOverlay;

/// <summary>Går noget helt galt, skal brugeren have det at vide. Før lukkede Apollo bare uden et ord.</summary>
internal static class Crash
{
    private static int _told;
    internal static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Apollo", "error.txt");

    /// <summary>Kaldes som det allerførste, før noget fra WPF er i brug.</summary>
    public static void Watch() => AppDomain.CurrentDomain.UnhandledException += (_, e) => Tell(e.ExceptionObject as Exception);

    /// <summary>Teksten, man kan sende videre. Navnet på Windows-brugeren bliver fjernet.</summary>
    internal static string Describe(Exception? e)
    {
        string text = $"Apollo {typeof(Crash).Assembly.GetName().Version?.ToString(3)}\r\nWindows {Environment.OSVersion.Version}\r\n.NET {Environment.Version}\r\n\r\n{e}";
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name = Environment.UserName;
        if (home.Length > 3) text = text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return name.Length > 2 ? text.Replace("\\" + name + "\\", "\\user\\", StringComparison.OrdinalIgnoreCase) : text;
    }

    private static void Tell(Exception? e)
    {
        if (System.Threading.Interlocked.Exchange(ref _told, 1) != 0) return;
        string text = Describe(e), where = "";
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, text); where = "\n\nMore details are saved here:\n%AppData%\\Apollo\\error.txt"; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } // så vises beskeden bare uden filen
        string first = $"{e?.GetType().Name}: {e?.Message}"; if (first.Length > 300) first = first[..300] + "...";
        MessageBoxW(IntPtr.Zero, $"Apollo ran into a problem and has to close.\n\n{Describe(null).Trim()}\n{first}{where}\n\nPlease send a screenshot of this message on the Discord.", "Apollo", 0x10 | 0x10000);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr owner, string text, string title, uint kind);
}