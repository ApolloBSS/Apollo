using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BssOverlay;

/// <summary>Hvad serveren siger om den her Apollo.</summary>
public enum ProState { SignedOut, Yes, NotPaid, Away }

/// <summary>En pc, medlemskabet bruges på. Serveren kender ikke pc'ens navn.</summary>
public sealed record ProPc(string Id, bool Mine, long Seen);
public sealed record ProAccount(string Name, ProPc[] Pcs, int Most);

/// <summary>
/// Login til Apollo Pro. Man logger ind på Patreons og Discords egne sider i browseren, så Apollo ser aldrig en adgangskode.
/// Apollo laver selv en tilfældig nøgle til pc'en og viser den til serveren, som ved, om der er betalt.
/// </summary>
public static class Pro
{
    public const bool IsPro = false;
    /// <summary>Serverens adresse. Er den tom, findes Pro ikke endnu, og menuen viser intet om den.</summary>
    internal static string Server = "https://apollo-pro.apollobss.workers.dev";
    /// <summary>Den offentlige halvdel af serverens nøgle. Med den kan Apollo se, at et pas er ægte, også uden net.</summary>
    internal static string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEAvdRs4GHob1pf9kt122w1M/3UkHr3uZAaYaPdZpnw3BqIHr7oZngIRmA3lKdFT0raSbeQdEmd9NWB4mYazsLnA==";
    internal static string? Folder;
    internal static Func<DateTimeOffset> Now = () => DateTimeOffset.UtcNow;
    internal static Action<Uri> Browse = url => { try { using var _ = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); } catch (Win32Exception) { } };
    private static readonly byte[] Mark = Encoding.UTF8.GetBytes("Apollo Pro");
    private static string? _key, _pass; private static string _name = ""; private static bool _read;

    /// <summary>Kontoen, som serveren sidst fortalte om den. Navnet er det fra Discord og ligger kun på den her pc.</summary>
    public static ProAccount Me { get; internal set; } = new("", [], 2);
    public static bool HasKey { get { Load(); return _key is not null; } }

    public static bool Offered => Server.Length > 0;
    private static string Path => System.IO.Path.Combine(Folder ?? System.IO.Path.GetDirectoryName(Settings.FilePath)!, "pro.dat");

    /// <summary>Er der købt Pro? Svaret kommer fra passet, så det virker også uden net. Passet gælder i 2 dage fra man loggede ind.</summary>
    public static bool Active { get { Load(); return Good(_pass); } }
    /// <summary>Så længe gælder loginet. Null, hvis man ikke er logget ind.</summary>
    public static DateTimeOffset? Until { get { Load(); return Good(_pass) ? _until : null; } }
    private static DateTimeOffset _until;
    /// <summary>Har man været logget ind på den her pc, men er de 2 dage gået? Så skal man bare logge ind igen.</summary>
    public static bool Again { get { Load(); return _key is not null && _name.Length > 0 && !Good(_pass); } }
    /// <summary>Er der så lidt tid tilbage, at man hellere må logge ind nu end midt i spillet?</summary>
    public static bool Soon => Until is { } end && end - Now() < TimeSpan.FromHours(6);
    public static bool SignedIn { get { Load(); return _key is not null && _pass is not null; } }

    private static void Load()
    {
        if (_read) return; _read = true;
        if (Settings.TestMode && Folder is null) return;
        try { var parts = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Path), Mark, DataProtectionScope.CurrentUser)).Split('\n'); if (parts.Length == 3 && parts[0].Length == 43) { (_key, _pass, _name) = (parts[0], parts[1].Length > 0 ? parts[1] : null, parts[2]); Me = Me with { Name = _name }; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException) { }
    }

    /// <summary>Gemt, så kun den her Windows-bruger på den her pc kan læse det. En kopi af filen virker ikke hos en anden.</summary>
    private static void Save()
    {
        if (Settings.TestMode && Folder is null) return;
        try
        {
            if (_key is null) { File.Delete(Path); return; }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!); File.WriteAllBytes(Path + ".new", ProtectedData.Protect(Encoding.UTF8.GetBytes(_key + "\n" + _pass + "\n" + _name), Mark, DataProtectionScope.CurrentUser)); File.Move(Path + ".new", Path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { }
    }
    internal static void Forget() { _key = _pass = null; _name = ""; Me = new("", [], 2); _read = false; }

    private static string Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Bytes(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight((s.Length + 3) / 4 * 4, '='));
    private static string Device => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_key!))).ToLowerInvariant();

    /// <summary>De fire tal, der også står på siden i browseren.</summary>
    public static string Code { get { Load(); return _key is null ? "" : (Convert.ToUInt32(Device[..8], 16) % 10000).ToString("0000"); } }

    /// <summary>Er passet lavet af serveren, til den her pc, og gælder det stadig?</summary>
    internal static bool Good(string? pass)
    {
        if (pass is null || _key is null || PublicKey.Length == 0) return false;
        try
        {
            var p = pass.Split('.'); if (p.Length != 2) return false;
            using var key = ECDsa.Create(); key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
            if (!key.VerifyData(Encoding.UTF8.GetBytes(p[0]), Bytes(p[1]), HashAlgorithmName.SHA256)) return false;
            using var doc = JsonDocument.Parse(Bytes(p[0])); var r = doc.RootElement; long ends = r.GetProperty("e").GetInt64(), now = Now().ToUnixTimeSeconds();
            if (r.GetProperty("v").GetInt32() != 1 || r.GetProperty("d").GetString() != Device || ends <= now || ends >= now + 8 * 86400) return false;
            if (ReferenceEquals(pass, _pass)) _until = DateTimeOffset.FromUnixTimeSeconds(ends); return true; // et ur, der er stillet tilbage, giver ikke Pro for altid
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException) { return false; }
    }

    internal static AuthenticationHeaderValue? Badge { get { Load(); return _key is null ? null : new("Apollo", _key); } }
    private static async Task<(int Code, string Text)> Send(string path, CancellationToken stop)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 1_000_000 }; using var ask = new HttpRequestMessage(HttpMethod.Post, Server + path);
        ask.Headers.TryAddWithoutValidation("User-Agent", "Apollo"); ask.Headers.Authorization = Badge;
        using var answer = await client.SendAsync(ask, stop).ConfigureAwait(false); return ((int)answer.StatusCode, await answer.Content.ReadAsStringAsync(stop).ConfigureAwait(false));
    }

    /// <summary>Spørger serveren og fornyer passet. Uden login spørges der slet ikke.</summary>
    /// <param name="fresh">Skal serveren spørge Patreon igen med det samme?</param>
    /// <param name="login">Er man ved at logge ind? Så tæller kun det nye login, og det gamle pas bliver liggende, til det nye er der.</param>
    public static async Task<ProState> Ask(bool fresh = false, CancellationToken stop = default, bool login = false)
    {
        Load(); if (!Offered || _key is null) return ProState.SignedOut;
        try
        {
            var (code, text) = await Send(login ? "/pass?login=1" : fresh ? "/pass?fresh=1" : "/pass", stop).ConfigureAwait(false);
            if (code == 200)
            {
                using var doc = JsonDocument.Parse(text); string? pass = doc.RootElement.TryGetProperty("pass", out var p) ? p.GetString() : null;
                if (!Good(pass)) return ProState.Away; _pass = pass; ReadAccount(doc.RootElement); Save(); return ProState.Yes;
            }
            if (code == 401) { if (_pass is not null && !login) { _pass = null; Save(); } return ProState.SignedOut; }
            if (code == 403) { using var doc = JsonDocument.Parse(text); Why = doc.RootElement.TryGetProperty("message", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString()! : ""; if (!login) _pass = null; return ProState.NotPaid; }
            if (code == 402) { _pass = null; Save(); return ProState.NotPaid; }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException || e is OperationCanceledException && !stop.IsCancellationRequested) { }
        return ProState.Away;
    }

    /// <summary>Serverens forklaring, når den sagde nej til et login.</summary>
    public static string Why { get; private set; } = "";

    private static void ReadAccount(JsonElement r)
    {
        if (r.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString()!.ReplaceLineEndings(" ").Trim() is { Length: > 0 } name) _name = name.Length > 40 ? name[..40] : name;
        var pcs = new System.Collections.Generic.List<ProPc>(); if (r.TryGetProperty("pcs", out var list) && list.ValueKind == JsonValueKind.Array) foreach (var p in list.EnumerateArray()) pcs.Add(new(p.GetProperty("id").GetString()!, p.GetProperty("mine").GetBoolean(), p.GetProperty("seen").GetInt64()));
        Me = new(_name, [.. pcs], r.TryGetProperty("most", out var m) && m.TryGetInt32(out int most) ? most : 2);
    }

    public static async Task<bool> RemovePc(string id) { try { return (await Send("/remove?id=" + Uri.EscapeDataString(id), default).ConfigureAwait(false)).Code == 200; } catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { return false; } }

    /// <summary>Åbner login i browseren og venter, til serveren siger ja, eller brugeren fortryder.</summary>
    /// <param name="shown">Kaldes med de fire tal, før browseren åbner.</param>
    public static async Task<bool> SignIn(Action<string> shown, CancellationToken stop, double seconds = 2.5)
    {
        Load(); if (!Offered) return false;
        // Har pc'en været logget ind før, bruges den samme nøgle. Ellers ville hvert login tælle som en ny pc, og der er en grænse for dem.
        bool known = _key is not null && File.Exists(Path); Why = "";
        if (!known) { _key = Url(RandomNumberGenerator.GetBytes(32)); _pass = null; _name = ""; Me = new("", [], 2); }
        else try { await Send("/begin", stop).ConfigureAwait(false); } catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested) { }
        shown(Code); Browse(new Uri($"{Server}/login?device={Device}"));
        for (var end = DateTime.UtcNow.AddMinutes(10); DateTime.UtcNow < end;)
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), stop).ConfigureAwait(false);
            var said = await Ask(false, stop, true).ConfigureAwait(false); if (said == ProState.Yes) return true;
            if (said == ProState.NotPaid)
            {
                if (Why.Length == 0) Why = "You have not bought Apollo Pro yet.";
                if (!known) _key = null; else if (!Active) { _pass = null; _name = ""; Me = new("", [], 2); } // nøglen bliver, så næste forsøg ikke er en ny pc
                Save(); return false;
            }
        }
        return false;
    }

    public static async Task SignOut() { try { if (Offered && Badge is not null) await Send("/signout", default).ConfigureAwait(false); } catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { } _key = _pass = null; _name = ""; Me = new("", [], 2); Save(); }
}
