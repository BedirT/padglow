namespace Padglow;

/// <summary>padglow.exe --selftest out.txt : checks the battery smoothing rules. Exit code 0 = all passed.</summary>
internal static class SelfTest
{
    public static int Run(string outPath)
    {
        var lines = new List<string>();
        int failures = 0;
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        PadState Pad(int shown)
        {
            var s = new PadState("TEST", new PadRecord { LastBattery = -1 }) { Level = shown, ActiveReaders = 1 };
            return s;
        }

        // Feeds (secondsFromStart, raw, charge) readings; returns the final shown level.
        int Feed(PadState s, params (double sec, int raw, ChargeState charge)[] readings)
        {
            foreach (var (sec, raw, charge) in readings)
                s.Level = BatterySmoother.Next(s, raw, charge, t0.AddSeconds(sec));
            return s.Level;
        }

        void Check(string name, int actual, int expected)
        {
            bool ok = actual == expected;
            if (!ok) failures++;
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: shown {actual}, expected {expected}");
        }

        Check("player lights: automatic follows the number", new PadRecord { Slot = 3 }.ShownLights, 3);
        Check("player lights: automatic stops at 5", new PadRecord { Slot = 8 }.ShownLights, 5);
        Check("player lights: a picked pattern wins", new PadRecord { Slot = 3, Lights = 1 }.ShownLights, 1);

        const ChargeState D = ChargeState.Discharging, C = ChargeState.Charging;

        Check("on battery: short dip 100->95 is ignored",
            Feed(Pad(10), (0, 9, D), (20, 9, D), (30, 10, D), (40, 9, D), (60, 10, D)), 10);

        Check("on battery: dip that holds 50 s is shown",
            Feed(Pad(10), (0, 9, D), (25, 9, D), (50, 9, D)), 9);

        Check("on battery: bounce back up 95->100 is ignored",
            Feed(Pad(9), (0, 10, D), (60, 10, D), (120, 10, D)), 9);

        var reconnectShort = Pad(9);
        reconnectShort.FreshConnection = true;
        reconnectShort.OfflineFor = TimeSpan.FromMinutes(3);
        Check("reconnect after 3 min: 95 stays 95 (your case)",
            Feed(reconnectShort, (0, 10, D), (60, 10, D)), 9);

        var reconnectLong = Pad(9);
        reconnectLong.FreshConnection = true;
        reconnectLong.OfflineFor = TimeSpan.FromMinutes(45);
        Check("reconnect after 45 min: new reading trusted", Feed(reconnectLong, (0, 10, D)), 10);

        var chargedWhileOff = Pad(4);
        chargedWhileOff.FreshConnection = true;
        chargedWhileOff.OfflineFor = TimeSpan.FromMinutes(5);
        Check("reconnect with a big jump (charged on a wall plug): trusted", Feed(chargedWhileOff, (0, 8, D)), 8);

        Check("charging: dip down is ignored",
            Feed(Pad(5), (0, 4, C), (60, 4, C), (120, 5, C)), 5);

        Check("charging: rise that holds is shown",
            Feed(Pad(5), (0, 6, C), (30, 6, C), (50, 6, C)), 6);

        Check("charging: brief rise then back is ignored",
            Feed(Pad(5), (0, 6, C), (20, 5, C), (40, 6, C), (60, 6, C)), 5);

        Check("full: shown at once", Feed(Pad(8), (0, 9, ChargeState.Full)), 10);

        Check("unknown start: first reading taken", Feed(Pad(-1), (0, 7, D)), 7);

        // ---- Charge time estimate ----
        void CheckRange(string name, double actual, double min, double max)
        {
            bool ok = actual >= min && actual <= max;
            if (!ok) failures++;
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {actual:0.#}, expected {min}-{max}");
        }

        var fresh = new PadRecord();
        CheckRange("PC USB, nothing learned: typical rate", ChargeEstimate.MinutesPerStep(fresh, LinkType.Usb), 24, 24);
        CheckRange("charger, nothing learned: typical rate", ChargeEstimate.MinutesPerStep(fresh, LinkType.Bluetooth), 16, 16);

        var oneSlow = new PadRecord();
        ChargeEstimate.Learn(oneSlow, LinkType.Usb, 75);
        CheckRange("one slow 75-min step can't dominate (your case)", ChargeEstimate.MinutesPerStep(oneSlow, LinkType.Usb), 25, 36);

        var consistent = new PadRecord();
        for (int i = 0; i < 6; i++) ChargeEstimate.Learn(consistent, LinkType.Bluetooth, 12);
        CheckRange("many fast charger steps are believed", ChargeEstimate.MinutesPerStep(consistent, LinkType.Bluetooth), 12, 14);
        CheckRange("charger speed doesn't leak into PC speed", ChargeEstimate.MinutesPerStep(consistent, LinkType.Usb), 24, 24);

        var level7 = new PadState("T7", oneSlow) { Level = 7, Charge = ChargeState.Charging, Link = LinkType.Usb, ActiveReaders = 1 };
        level7.ChargeStepStartUtc = t0;
        level7.ChargeStepObserved = true;
        var est = ChargeEstimate.For(level7, t0)!.Value;
        CheckRange("~75% on PC USB after one slow step: hours to full", est.Full.TotalHours, 1.3, 2.3);

        // ---- Signal score (game-feel scale), using real readings from 4 controllers on one Bluetooth chip ----
        CheckRange("next to antenna (7.0 ms, jitter 4.3, 0% lost): good", new LinkQuality(7.0, 4.3, 0).Score, 95, 100);
        CheckRange("far corner (12 ms, jitter 10.7, 0% lost): still good", new LinkQuality(12.2, 10.7, 0).Score, 80, 100);
        CheckRange("3% lost updates: okay at best", new LinkQuality(7, 4, 3).Score, 55, 80);
        CheckRange("2% lag spikes: noticeable", new LinkQuality(8, 8, 0, 2).Score, 55, 80);
        CheckRange("really bad link (25 ms, 8% lost): poor", new LinkQuality(25, 20, 8).Score, 0, 55);

        lines.Add(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        File.WriteAllLines(outPath, lines);
        return failures == 0 ? 0 : 1;
    }
}
