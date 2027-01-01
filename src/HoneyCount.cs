using System;

namespace BssOverlay;

/// <summary>
/// Tæller honningen i et boost ud fra det beløb, der står i spillet. Et beløb tæller først, når det næste passer med det, eller når det har stået lidt.
/// Så kan et fejllæst ciffer aldrig blive til honning, man har tjent eller brugt.
/// </summary>
public sealed class HoneyCount
{
    /// <summary>Så længe skal et beløb stå, før det tæller af sig selv. Og så længe kan et spring fortrydes igen.</summary>
    private const double Stands = 1.5, Regret = 4;
    private long? _next; private double _nextAt, _rate;
    private long _biggest;
    private (double At, long From, long Size) _up, _down;

    public long? Start { get; private set; }
    public long? End { get; private set; }
    /// <summary>Hvornår honningen blev set første og sidste gang.</summary>
    public double Began { get; private set; } = double.NaN;
    public double Seen { get; private set; } = double.NaN;
    public long Spent { get; private set; }

    public void Clear() { Start = End = _next = null; Spent = _biggest = 0; _rate = 0; _up = _down = default; Began = Seen = double.NaN; }

    /// <param name="rate">Spillets eget tal pr. sekund. Det siger, hvor store spring der er til at tro på.</param>
    public void Feed(long? honey, long? rate, double now)
    {
        if (rate is { } r) _rate = Math.Max(r, _rate * 0.98);
        if (honey is not { } h) return; if (double.IsNaN(Began)) Began = now; Seen = now;
        if (h == End && _next != h) { _next = h; _nextAt = now; return; }
        if (_next is { } n && h != n && h > n && h - n <= Math.Max(Math.Max(n / 50, 1_000_000), _rate * 10)) Count(n, _nextAt);
        if (h != _next) { _next = h; _nextAt = now; }
        if (h != End && now - _nextAt >= Stands) Count(h, _nextAt);
    }

    /// <summary>Boostet er slut. Det sidste beløb når ikke at blive bekræftet, så det tæller kun, hvis springet ligner de andre.</summary>
    public void Finish() { if (_next is { } n && End is { } e && n > e && n - e <= 2 * _biggest) Count(n, _nextAt); }

    private void Count(long h, double at)
    {
        if (h == End) return;
        if (End is not { } old) { Start = End = h; return; }
        if (h > old)
        {
            // Beløbet var fejllæst for lavt og er nu tilbage: så er der ikke brugt noget.
            if (_down.Size > 0 && at - _down.At < Regret && h >= _down.From && h - old >= _down.Size) { Spent -= _down.Size; _down = default; }
            else { if (_up.Size == 0 || at - _up.At > Regret || h - old >= _up.Size) _up = (at, old, h - old); _biggest = Math.Max(_biggest, h - old); }
        }
        else if (_up.Size > 0 && at - _up.At < Regret && h >= _up.From && old - h <= _up.Size) _up = default; // fejllæst for højt
        else { Spent += old - h; _down = (at, old, old - h); }
        End = h;
    }
}
