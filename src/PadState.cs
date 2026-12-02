namespace Padglow;

internal enum ChargeState { Unknown, Discharging, Charging, Full, Error }

internal enum LinkType { None, Usb, Bluetooth }

/// <summary>Live state of one physical controller. Written by reader threads, read by the UI timer.</summary>
internal sealed class PadState
{
    public PadState(string id, PadRecord record)
    {
        Id = id;
        Record = record;
        Model = string.IsNullOrEmpty(record.Model) ? "DualSense" : record.Model;
        Battery = record.LastBattery;
        Level = record.LastBattery < 0 ? -1 : Math.Min(10, record.LastBattery / 10);
        Charge = record.LastCharge;
        LastSeenUtc = record.LastSeenUtc ?? default;
    }

    public string Id { get; }
    public PadRecord Record { get; }
    public string Model { get; set; }
    public LinkType Link { get; set; }
    public int ActiveReaders;
    public bool Connected => Volatile.Read(ref ActiveReaders) > 0;

    /// <summary>The controller reports battery in 11 steps: 0–10 (each 10%). -1 = unknown.</summary>
    public int Level { get; set; }
    /// <summary>Approximate percentage derived from <see cref="Level"/> (0–100), or -1 when unknown.</summary>
    public int Battery { get; set; }
    public ChargeState Charge { get; set; }
    public DateTime LastSeenUtc { get; set; }
    public DateTime LastInputUtc { get; set; }

    /// <summary>Last unsmoothed level the controller reported (diagnostics).</summary>
    public int RawLevel { get; set; } = -1;
    /// <summary>A level change waiting to be confirmed by <see cref="BatterySmoother"/> (-1 = none).</summary>
    public int PendingLevel { get; set; } = -1;
    public DateTime PendingSinceUtc { get; set; }
    /// <summary>Set when a reader starts after the pad was off; cleared by the first battery reading.</summary>
    public bool FreshConnection { get; set; }
    public TimeSpan OfflineFor { get; set; }

    /// <summary>Connection quality, refreshed every couple of seconds (null until measured).</summary>
    public LinkQuality? Quality { get; set; }

    /// <summary>When the current 10% step started while charging (default = not charging).</summary>
    public DateTime ChargeStepStartUtc { get; set; }
    /// <summary>True when we saw the step begin, so the elapsed time inside it is known.</summary>
    public bool ChargeStepObserved { get; set; }

    public string MacDisplay =>
        Id.Length == 12 ? string.Join(":", Enumerable.Range(0, 6).Select(i => Id.Substring(i * 2, 2))) : Id;

    public static string ChargeText(ChargeState c) => c switch
    {
        ChargeState.Charging => "charging",
        ChargeState.Full => "fully charged",
        ChargeState.Discharging => "on battery",
        ChargeState.Error => "charging problem",
        _ => "reading battery…",
    };

    public static string LinkText(LinkType l) => l switch
    {
        LinkType.Usb => "USB",
        LinkType.Bluetooth => "Bluetooth",
        _ => "",
    };
}

/// <summary>
/// Time-to-full estimate. The controller only reports 10% steps, so we time how long each step takes
/// while charging and remember it per controller. Until one full step has been measured we assume
/// a typical DualSense rate (about 2.5–3 hours from empty).
/// </summary>
internal static class ChargeEstimate
{
    /// <summary>Typical minutes per 10% on a wall charger / power bank.</summary>
    public const double ChargerMinutesPerStep = 16;
    /// <summary>Typical minutes per 10% from a PC USB port (less power, and the pad is often in use).</summary>
    public const double PcMinutesPerStep = 24;

    // Robustness: measurements are capped, only the last few count, and the typical rate counts as
    // two extra "measurements", so one odd step (pad busy rumbling, port briefly sleeping) can't dominate.
    private const int KeepSamples = 6;
    private const double PriorWeight = 2;
    private const double MinSample = 6, MaxSample = 50;

    public readonly record struct Result(TimeSpan NextStep, TimeSpan Full, bool ToppingOff, bool Learned);

    public static void Learn(PadRecord record, LinkType link, double minutes)
    {
        var samples = link == LinkType.Usb ? record.ChargeStepsPc : record.ChargeStepsCharger;
        samples.Add(Math.Round(minutes, 1));
        while (samples.Count > KeepSamples) samples.RemoveAt(0);
    }

    /// <summary>Blended minutes per 10% step for this connection type.</summary>
    public static double MinutesPerStep(PadRecord record, LinkType link)
    {
        bool pc = link == LinkType.Usb;
        var samples = (pc ? record.ChargeStepsPc : record.ChargeStepsCharger) ?? new List<double>();
        double prior = pc ? PcMinutesPerStep : ChargerMinutesPerStep;
        double sum = prior * PriorWeight + samples.Sum(m => Math.Clamp(m, MinSample, MaxSample));
        return sum / (PriorWeight + samples.Count);
    }

    public static Result? For(PadState s, DateTime now)
    {
        if (!s.Connected || s.Charge != ChargeState.Charging || s.Level < 0) return null;

        double perStep = MinutesPerStep(s.Record, s.Link);
        double elapsed = s.ChargeStepStartUtc == default ? 0 : Math.Max(0, (now - s.ChargeStepStartUtc).TotalMinutes);
        bool learned = (s.Link == LinkType.Usb ? s.Record.ChargeStepsPc : s.Record.ChargeStepsCharger)?.Count > 0;

        if (s.Level >= 10)
        {
            // Last stretch: the pad reports 100% but is still topping off.
            double left = Math.Max(2, perStep / 2 - elapsed);
            return new Result(TimeSpan.Zero, TimeSpan.FromMinutes(left), ToppingOff: true, learned);
        }

        // If we joined mid-step, assume we are halfway through it.
        double stepLeft = Math.Max(1, (s.ChargeStepObserved ? perStep : perStep / 2) - elapsed);
        int stepsAfter = Math.Max(0, 9 - s.Level);
        double full = stepLeft + stepsAfter * perStep + perStep / 2; // + top-off at 100%
        return new Result(TimeSpan.FromMinutes(stepLeft), TimeSpan.FromMinutes(full), ToppingOff: false, learned);
    }

    public static string Format(TimeSpan t)
    {
        int minutes = (int)Math.Ceiling(t.TotalMinutes);
        if (minutes < 60) return $"{minutes} min";
        int rounded = (int)Math.Round(minutes / 5.0) * 5;
        return rounded % 60 == 0 ? $"{rounded / 60} h" : $"{rounded / 60} h {rounded % 60:00} min";
    }
}
