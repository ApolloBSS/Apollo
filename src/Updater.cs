using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BssOverlay;

/// <summary>En nyere udgave på GitHub.</summary>
/// <param name="Name">Som den hedder i menuen: "3.2".</param>
/// <param name="Sha256">Filens kontroltal, som GitHub selv har regnet ud.</param>
/// <param name="Pro">Fra Pro-serveren, som kun giver filen til dem, der har betalt.</param>
public sealed record NewVersion(Version Number, string Name, Uri File, long Size, string Sha256, bool Pro = false)
{
    public string Full => (Pro ? "Apollo Pro " : "Apollo ") + Name;
}

/// <summary>Går noget galt, er det her teksten, brugeren får at se.</summary>
public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Opdaterer Apollo fra Apollos egen side på GitHub. Den spørger kun, om der er en nyere udgave, og sender ikke noget om brugeren.
/// Filen hentes først, når brugeren selv trykker, og den bruges kun, hvis størrelsen og kontroltallet passer.
/// </summary>
public static class Updater
{
    public const string Page = "https://github.com/ApolloBSS/Apollo/releases/latest";
    internal static string Api = "https://api.github.com/repos/ApolloBSS/Apollo/releases/latest", Files = "https://github.com/ApolloBSS/Apollo/releases/download/";
    internal static Version Mine = Whole(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0));
    private const long Most = 400_000_000;
    private const string Fetched = ".download", Before = ".before-update";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Den fil, der er hentet og godkendt, og dens kontroltal.</summary>
    private static (string Path, string Sum)? _checked;

    /// <summary>Er der byttet, skal den nye udgave åbnes, når den her er helt lukket.</summary>
    internal static bool Restart { get; set; }

    /// <summary>"3.1" og "3.1.0" er den samme udgave.</summary>
    private static Version Whole(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build)); internal static string Short(Version v) => v.Build > 0 ? v.ToString(3) : v.ToString(2);

    /// <param name="pro">Kun Pro-serveren får vist pc'ens nøgle, og den må ikke sende videre til andre.</param>
    private static HttpClient Client(bool pro = false)
    {
        var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = !pro, MaxAutomaticRedirections = 5 }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 4_000_000, DefaultRequestHeaders = { { "User-Agent", "Apollo" }, { "Accept", "application/vnd.github+json, application/octet-stream" } } };
        if (pro) c.DefaultRequestHeaders.Authorization = BssOverlay.Pro.Badge; return c;
    }

    /// <summary>
    /// Den nyeste udgave til den her bruger. Har man betalt, kommer den fra Pro-serveren, ellers fra GitHub.
    /// Er man logget ind, men serveren svarer ikke, hentes intet: så kan den gratis aldrig komme til at erstatte Pro ved en fejl.
    /// </summary>
    /// <remarks>Skal man bare logge ind igen efter de 2 dage, tilbydes den gratis kun, når man selv spørger. Man kan altid opdatere uden Pro.</remarks>
    public static async Task<(NewVersion? New, ProState Pro)> LookAll(bool early = false, bool asked = false)
    {
        var pro = await BssOverlay.Pro.Ask().ConfigureAwait(false);
        return (pro switch { ProState.Yes => await LookPro(early).ConfigureAwait(false), ProState.Away => null, ProState.SignedOut when BssOverlay.Pro.IsPro && BssOverlay.Pro.Again && !asked => null, _ => await Look().ConfigureAwait(false) }, pro);
    }

    private static async Task<NewVersion?> LookPro(bool early)
    {
        try
        {
            using var client = Client(true); using var stop = new CancellationTokenSource(Patience);
            return Read(await client.GetStringAsync(BssOverlay.Pro.Server + (early ? "/latest?early=1" : "/latest"), stop.Token).ConfigureAwait(false), Mine, true);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or JsonException) { throw new UpdateException(Refused(e) ?? "Could not reach Apollo Pro. Check your internet and try again.", e); }
    }

    /// <summary>Siger serveren selv nej, er det ikke nettets skyld.</summary>
    private static string? Refused(Exception e) => e is HttpRequestException { StatusCode: HttpStatusCode.PaymentRequired } ? "Your Patreon membership does not have Apollo Pro right now." : e is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } ? "Sign in to Apollo Pro again." : e is HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable } ? "Apollo Pro is not ready right now. Try again later." : null;

    /// <summary>Den nyeste gratis udgave, hvis den er nyere end den her. Ellers null.</summary>
    public static async Task<NewVersion?> Look()
    {
        try
        {
            using var client = Client(); using var stop = new CancellationTokenSource(Patience);
            return Read(await client.GetStringAsync(Api, stop.Token).ConfigureAwait(false), Mine);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or JsonException) { throw new UpdateException("Could not reach GitHub. Check your internet and try again.", e); }
    }

    /// <summary>Læser svaret fra GitHub. Mangler der noget, eller peger filen et andet sted hen, er der ingen opdatering.</summary>
    internal static NewVersion? Read(string json, Version mine, bool pro = false)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        static string Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static bool Yes(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        if (root.ValueKind != JsonValueKind.Object || Yes(root, "draft") || Yes(root, "prerelease")) return null;
        string name = Text(root, "tag_name").TrimStart('v', 'V');
        if (!Version.TryParse(name, out var number) || (number = Whole(number)) < mine || number == mine && (!pro || BssOverlay.Pro.IsPro)) return null; // fra gratis til Pro er det samme nummer nok
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray())
        {
            if (Text(a, "name") != "Apollo.exe") continue;
            string sum = Text(a, "digest"), url = Text(a, "browser_download_url");
            if (!sum.StartsWith("sha256:", StringComparison.Ordinal) || sum.Length != 71 || !url.StartsWith(pro ? BssOverlay.Pro.Server + "/file/" : Files, StringComparison.Ordinal) || !Uri.TryCreate(url, UriKind.Absolute, out var file)) return null;
            if (!a.TryGetProperty("size", out var size) || !size.TryGetInt64(out long bytes) || bytes is <= 0 or > Most) return null;
            return new NewVersion(number, name, file, bytes, sum[7..], pro);
        }
        return null;
    }

    /// <summary>Henter filen ved siden af Apollo og undersøger den. Den gamle bliver ikke rørt.</summary>
    /// <param name="exe">Apollos egen fil.</param>
    public static async Task Fetch(NewVersion v, string exe, Action<double> progress, CancellationToken stop)
    {
        string path = exe + Fetched;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long got = 0;
            FileStream to;
            try { to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UpdateException("Apollo cannot save files in its own folder. Move Apollo.exe to another folder, or download it yourself.", e); }
            await using (to)
            {
                using var client = Client(v.Pro); using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop); slow.CancelAfter(Patience);
                using var answer = await client.GetAsync(v.File, HttpCompletionOption.ResponseHeadersRead, slow.Token).ConfigureAwait(false); answer.EnsureSuccessStatusCode();
                await using var from = await answer.Content.ReadAsStreamAsync(slow.Token).ConfigureAwait(false);
                var part = new byte[1 << 16];
                while (true)
                {
                    slow.CancelAfter(Patience); int n = await from.ReadAsync(part, slow.Token).ConfigureAwait(false); if (n == 0) break;
                    if ((got += n) > v.Size) break;
                    hash.AppendData(part, 0, n); await to.WriteAsync(part.AsMemory(0, n), slow.Token).ConfigureAwait(false); progress((double)got / v.Size);
                }
            }
            if (got != v.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(v.Sha256, StringComparison.OrdinalIgnoreCase)) throw new UpdateException("The file did not arrive correctly, so it was not used. Try again.");
            // En fil, der ikke selv siger, at den er nyere, ville blive tilbudt igen og igen.
            var info = FileVersionInfo.GetVersionInfo(path);
            var number = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
            if (info.ProductName != (v.Pro ? "Apollo Pro" : "Apollo") || number != v.Number || number < Mine || number == Mine && (!v.Pro || BssOverlay.Pro.IsPro)) throw new UpdateException($"The file is not {v.Full}, so it was not used.");
            _checked = (path, v.Sha256);
        }
        catch (Exception e)
        {
            Remove(path);
            if (e is UpdateException || stop.IsCancellationRequested) throw;
            if (e is HttpRequestException or HttpIOException or OperationCanceledException || e.InnerException is System.Net.Sockets.SocketException) throw new UpdateException(Refused(e) ?? "The download stopped. Check your internet and try again.", e);
            if (e is IOException or UnauthorizedAccessException) throw new UpdateException("The file could not be saved. Check that there is room on your disk, and try again.", e);
            throw;
        }
    }

    /// <summary>Sætter den nye fil på den gamles plads. Windows tillader, at et program, der kører, får et nyt navn. Går det galt, kommer den gamle tilbage.</summary>
    public static void Swap(string exe)
    {
        string old = exe + Before;
        try
        {
            // Filen har måske ligget lidt. Er den ændret, siden den blev godkendt, bruges den ikke.
            if (_checked is { } ok && ok.Path == exe + Fetched)
            {
                bool same; using (var file = new FileStream(ok.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) same = Convert.ToHexString(SHA256.HashData(file)).Equals(ok.Sum, StringComparison.OrdinalIgnoreCase);
                if (!same) { Remove(ok.Path); throw new UpdateException("The new file was changed after the download, so it was not used. Try again."); }
            }
            File.Delete(old); File.Move(exe, old);
            try { File.Move(exe + Fetched, exe); } catch { File.Move(old, exe); throw; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Remove(exe + Fetched); throw new UpdateException("Windows would not let Apollo replace its file. Nothing was changed. Try again, or download it yourself.", e); }
    }

    /// <summary>Åbner den nye udgave. Kan den ikke åbnes, kommer den gamle tilbage. Kaldes, når alt er gemt og lukket.</summary>
    internal static bool Open(string exe, string arguments = "")
    {
        try { using var p = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! }); return true; }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            try { if (File.Exists(exe + Before)) { File.Delete(exe); File.Move(exe + Before, exe); } } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>
    /// Det allersidste, Apollo gør: bytter filen og åbner den nye. Apollo er én fil, og .NET henter dele af den undervejs,
    /// så den må ikke byttes, før alt andet er færdigt. Svaret er en besked til brugeren, hvis noget gik galt.
    /// </summary>
    internal static string? Finish(string exe, string arguments = "")
    {
        using (var me = Process.GetCurrentProcess()) _ = me.Id; _ = new ProcessStartInfo(exe).FileName; // så er den del hentet, før filen byttes
        try { Swap(exe); } catch (UpdateException e) { Open(exe, arguments); return e.Message; }
        return Open(exe, arguments) ? null : "The new version could not open, so the old one is back. Open Apollo again.";
    }

    /// <summary>Den nye udgave har kørt lidt, så den gamle fil og en halv download kan fjernes. Kun de to filer, Apollo selv har lavet.</summary>
    internal static async Task Clean(string exe, double after = 10)
    {
        await Task.Delay(TimeSpan.FromSeconds(after)).ConfigureAwait(false);
        for (int i = 0; i < 5 && File.Exists(exe + Before) && !Remove(exe + Before); i++) await Task.Delay(1000).ConfigureAwait(false);
    }

    private static bool Remove(string path) { try { File.Delete(path); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
}
