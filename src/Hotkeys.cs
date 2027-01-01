using System;
using System.Linq;
using System.Windows.Input;
using K = System.Windows.Input.Key;

namespace BssOverlay;

/// <summary>Det, Apollos egne genvejstaster kan. Rækkefølgen er den, de gemmes i.</summary>
public enum Hot { Tiles, Profile, Prices, Boost, Macro, Macro2 }

/// <summary>
/// Genvejstasterne, som brugeren selv kan ændre. Et tal er tastens Windows-nummer, plus 256 gange de taster, der skal holdes nede (1 Alt, 2 Ctrl, 4 Shift). 0 er ingen.
/// Windows giver kun besked om netop de taster, og så får andre programmer dem ikke. Derfor må de ikke være nogen, man skriver med.
/// </summary>
public static class Hotkeys
{
    public const int Alt = 1, Ctrl = 2, Shift = 4;
    public static readonly string[] Names = ["Show or hide everything", "Next profile", "Values window", "Start or stop boost", "Start or stop hotbar macro 1", "Start or stop hotbar macro 2"];
    /// <summary>F7, F6, F10, F8, F9 og Ctrl + F9.</summary>
    public static int[] Normal => [0x76, 0x75, 0x79, 0x77, 0x78, 0x78 | Ctrl << 8];

    public static int Make(int key, int held) => key | held << 8;
    public static int Key(int hot) => hot & 0xFF;
    public static int Held(int hot) => hot >> 8;

    /// <summary>Hvorfor kan den ikke bruges? null, når den kan.</summary>
    public static string? Refuse(int hot)
    {
        int key = Key(hot), held = Held(hot); var k = KeyInterop.KeyFromVirtualKey(key);
        if (hot <= 0 || held > 7 || k == K.None || IsHeld(key)) return "That one can't be used. Pick another.";
        if (key is 1 or 2 or 4 or 5 or 6) return "Mouse buttons can't be used here. Pick a key.";
        if (k is K.Escape or K.Tab or K.Enter or K.Space or K.Back or K.CapsLock or K.F12) return "That one can't be used. Pick another.";
        if (k == K.F11 && held == 0) return "Roblox uses that one for full screen. Pick another.";
        if (k == K.F4 && (held & Alt) != 0) return "Alt + F4 closes the game. Pick another.";
        if (Alone(k)) return null;
        // Bogstaver, tal og tegn skal stadig kunne skrives i chatten. På mange tastaturer er Ctrl og Alt sammen det samme som AltGr, som også skriver tegn.
        if ((held & (Alt | Ctrl)) == 0) return "You need that one to play and chat. Hold Ctrl or Alt with it, or pick an F key.";
        if ((held & (Alt | Ctrl)) == (Alt | Ctrl)) return "Ctrl and Alt together types symbols on many keyboards. Use only one of them.";
        if (held == Ctrl && k is (K.C or K.V or K.X or K.Z or K.A or K.S or K.W)) return "Other programs need that one. Pick another.";
        return null;
    }

    /// <summary>Taster, man hverken skriver eller spiller med.</summary>
    private static bool Alone(K k) => k is >= K.F1 and <= K.F24 or >= K.NumPad0 and <= K.Divide
        or K.Insert or K.Delete or K.Home or K.End or K.PageUp or K.PageDown or K.Pause or K.Scroll;

    /// <summary>Er det en af dem, man holder nede sammen med en anden?</summary>
    public static bool IsHeld(int key) => key is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);

    public static string Name(int hot)
    {
        if (hot == 0) return "Not set";
        int held = Held(hot); var k = KeyInterop.KeyFromVirtualKey(Key(hot));
        string name = k == K.PageUp ? "Page Up" : k == K.PageDown ? "Page Down" : k == K.Scroll ? "Scroll Lock" : k switch { K.Multiply => "Num *", K.Add => "Num +", K.Subtract => "Num -", K.Divide => "Num /", K.Decimal => "Num .", _ => CameraTurn.Name(Key(hot)) };
        return ((held & Ctrl) != 0 ? "Ctrl + " : "") + ((held & Alt) != 0 ? "Alt + " : "") + ((held & Shift) != 0 ? "Shift + " : "") + name;
    }

    /// <summary>Brugbare og forskellige taster. Det, der ikke kan bruges, bliver til ingen tast.</summary>
    public static int[] Clean(int[]? keys)
    {
        var all = Normal; if (keys is null) return all;
        for (int i = 0; i < all.Length; i++) { if (i >= keys.Length) { if (all[..i].Contains(all[i])) all[i] = 0; continue; } int k = keys[i]; all[i] = k != 0 && Refuse(k) is null && !all[..i].Contains(k) ? k : 0; }
        return all;
    }
}