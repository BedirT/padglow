namespace Padglow;

/// <summary>
/// Steadies the controller's battery level. The DualSense derives its 0–10 level from battery voltage,
/// which sags under load (rumble, light bar) and recovers at rest or rises while charging, so near a
/// step boundary the raw reading flips back and forth. Rules:
/// <list type="bullet">
/// <item>On battery the shown level only goes down; while charging it only goes up.</item>
/// <item>A change is shown only after the new reading has held for <see cref="ConfirmAfter"/>.</item>
/// <item>"Full" is shown at once.</item>
/// <item>After reconnecting, the reading is trusted at once if the pad was away a long time or the
///       jump is big (e.g. it was charged on a wall plug while off).</item>
/// </list>
/// </summary>
internal static class BatterySmoother
{
    public static readonly TimeSpan ConfirmAfter = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan LongGap = TimeSpan.FromMinutes(20);

    /// <summary>Returns the level to show, updating the pending-change bookkeeping on <paramref name="s"/>.</summary>
    public static int Next(PadState s, int raw, ChargeState charge, DateTime now)
    {
        int shown = s.Level;
        if (charge == ChargeState.Full) return Accept(s, 10);
        if (charge == ChargeState.Error || raw < 0) return shown;
        if (shown < 0) return Accept(s, raw);

        if (s.FreshConnection)
        {
            s.FreshConnection = false;
            if (s.OfflineFor >= LongGap || Math.Abs(raw - shown) >= 2) return Accept(s, raw);
        }

        if (raw == shown)
        {
            s.PendingLevel = -1;
            return shown;
        }

        bool allowed = charge == ChargeState.Charging ? raw > shown : raw < shown;
        if (!allowed)
        {
            s.PendingLevel = -1; // a bounce the "wrong" way: ignore
            return shown;
        }

        if (s.PendingLevel != raw)
        {
            s.PendingLevel = raw;
            s.PendingSinceUtc = now;
            return shown;
        }
        return now - s.PendingSinceUtc >= ConfirmAfter ? Accept(s, raw) : shown;
    }

    private static int Accept(PadState s, int level)
    {
        s.PendingLevel = -1;
        s.FreshConnection = false;
        return level;
    }
}
