using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Padglow;

/// <summary>What we remember about one physical controller, keyed by its MAC address.</summary>
internal sealed class PadRecord
{
    public string Name { get; set; } = "";
    public int Color { get; set; }
    /// <summary>Stable 1-based slot. Picks the tray icon (so Windows remembers its taskbar position) and default colour.</summary>
    public int Slot { get; set; }
    /// <summary>How many player lights to show (1–5), 0 = automatic (follows the slot).</summary>
    public int Lights { get; set; }
    /// <summary>The player-light pattern actually shown, 1–5.</summary>
    [JsonIgnore]
    public int ShownLights => Lights is >= 1 and <= 5 ? Lights : Math.Clamp(Slot, 1, 5);
    public string Model { get; set; } = "";
    public int LastBattery { get; set; } = -1;
    public ChargeState LastCharge { get; set; }
    public DateTime? LastSeenUtc { get; set; }
    /// <summary>Old single learned value (v0.2); no longer used, kept so older files still load.</summary>
    public double ChargeMinutesPerStep { get; set; }
    /// <summary>Recent measured 10% charge steps (minutes) while plugged into a PC (USB data link).</summary>
    public List<double> ChargeStepsPc { get; set; } = new();
    /// <summary>Recent measured 10% charge steps (minutes) on a charger / power bank (Bluetooth link).</summary>
    public List<double> ChargeStepsCharger { get; set; } = new();
    /// <summary>The controller's physical shell colour (a <see cref="BodyColours"/> key), "" = not set.</summary>
    public string Body { get; set; } = "";
    /// <summary>Where this controller sits during a signal test ("Left seat"), "" = not set.</summary>
    public string Seat { get; set; } = "";
}

/// <summary>One controller's result in one signal test round.</summary>
internal sealed class SignalResult
{
    public string PadId { get; set; } = "";
    public string PadName { get; set; } = "";
    public string Seat { get; set; } = "";
    public double Score { get; set; }
    public double LatencyMs { get; set; }
    public double JitterMs { get; set; }
    public double LossPercent { get; set; }
    /// <summary>The controller disconnected during the test.</summary>
    public bool Dropped { get; set; }
}

/// <summary>One measured square of the room map.</summary>
internal sealed class RoomMapCell
{
    public int Col { get; set; }
    public int Row { get; set; }
    public double Score { get; set; }
    public double LatencyMs { get; set; }
    public double LossPercent { get; set; }
    public string PadName { get; set; } = "";
    public DateTime TimeUtc { get; set; }
}

/// <summary>A rough map of the room: a grid of squares, the antenna's square, and measured squares.</summary>
internal sealed class RoomMap
{
    public int Columns { get; set; } = 8;
    public int Rows { get; set; } = 5;
    public int AntennaCol { get; set; } = -1;
    public int AntennaRow { get; set; } = -1;
    public List<RoomMapCell> Cells { get; set; } = new();
    /// <summary>Where each controller is placed right now: controller id → [column, row]. Kept so "Measure again" works later.</summary>
    public Dictionary<string, int[]> Placed { get; set; } = new();
}

/// <summary>One signal test round: the antenna in one spot, all connected controllers measured for 30 s.</summary>
internal sealed class SignalTest
{
    public string Spot { get; set; } = "";
    public DateTime TimeUtc { get; set; }
    public List<SignalResult> Results { get; set; } = new();

    /// <summary>Average of the controllers, weighted towards the weakest seat (a spot is only as good as its worst seat).</summary>
    public double Overall => Results.Count == 0 ? 0
        : 0.7 * Results.Average(r => r.Score) + 0.3 * Results.Min(r => r.Score);
}

/// <summary>Physical controller shell colours, picked by the user (the controller doesn't report it).</summary>
internal static class BodyColours
{
    public sealed record Entry(string Key, string Name, Color Colour);

    public static readonly Entry[] All =
    {
        new("white", "White", Color.FromArgb(0xF4, 0xF3, 0xF0)),
        new("black", "Black", Color.FromArgb(0x22, 0x23, 0x28)),
        new("red", "Red", Color.FromArgb(0xC8, 0x20, 0x2F)),
        new("blue", "Blue", Color.FromArgb(0x3A, 0x5B, 0xD9)),
        new("pink", "Pink", Color.FromArgb(0xF3, 0xA6, 0xC0)),
        new("purple", "Purple", Color.FromArgb(0x5B, 0x3E, 0x9C)),
        new("grey", "Grey", Color.FromArgb(0x8E, 0x91, 0x96)),
        new("silver", "Silver", Color.FromArgb(0xC7, 0xCB, 0xD1)),
    };

    public static Entry? Find(string? key) => All.FirstOrDefault(e => e.Key == key);
}

internal sealed class AppSettings
{
    /// <summary>Set the controller's light bar and player LEDs to its padglow colour/number.</summary>
    public bool SyncLights { get; set; } = true;
    public bool ChargeTipDismissed { get; set; }
    /// <summary>Small corner pop-up when a controller connects, runs low or finishes charging.</summary>
    public bool ShowPopups { get; set; } = true;
    /// <summary>Quick translucent top-right alert when a controller drops past 50/30/20/10%.</summary>
    public bool BatteryAlerts { get; set; } = true;
    /// <summary>Hide the tray icon while no controller is on; it appears as soon as one connects.</summary>
    public bool HideWhenIdle { get; set; } = true;
    /// <summary>Which signal score formula saved results use (2 = tuned for game feel).</summary>
    public int ScoreScale { get; set; }
}

internal sealed class StoreData
{
    public Dictionary<string, PadRecord> Pads { get; set; } = new();
    public AppSettings Settings { get; set; } = new();
    public List<SignalTest> SignalTests { get; set; } = new();
    public RoomMap RoomMap { get; set; } = new();
}

/// <summary>Names, colours and last-known battery, saved to %APPDATA%\Padglow\pads.json.</summary>
internal sealed class Store
{
    public static readonly Color[] Palette =
    {
        Color.FromArgb(0x4C, 0x7D, 0xFF), // blue
        Color.FromArgb(0xFF, 0x5A, 0x5F), // coral red
        Color.FromArgb(0x2B, 0xB6, 0x73), // green
        Color.FromArgb(0xFF, 0xB0, 0x20), // amber
        Color.FromArgb(0x8E, 0x6C, 0xFF), // violet
        Color.FromArgb(0x22, 0xB8, 0xCF), // cyan
        Color.FromArgb(0xFF, 0x7A, 0x2F), // orange
        Color.FromArgb(0xF0, 0x62, 0xA8), // pink
    };

    // First-version palette, migrated to the one above on load.
    private static readonly int[] OldPalette =
    {
        Color.FromArgb(0x3B, 0x82, 0xF6).ToArgb(), Color.FromArgb(0xEF, 0x44, 0x44).ToArgb(),
        Color.FromArgb(0x22, 0xC5, 0x5E).ToArgb(), Color.FromArgb(0xF5, 0x9E, 0x0B).ToArgb(),
        Color.FromArgb(0xA8, 0x55, 0xF7).ToArgb(), Color.FromArgb(0x06, 0xB6, 0xD4).ToArgb(),
        Color.FromArgb(0xF9, 0x73, 0x16).ToArgb(), Color.FromArgb(0xEC, 0x48, 0x99).ToArgb(),
    };

    public AppSettings Settings => _data.Settings;

    /// <summary>The saved room map (edit it, then call <see cref="MarkDirty"/> and <see cref="SaveIfDirty"/>).</summary>
    public RoomMap RoomMap
    {
        get { lock (_gate) return _data.RoomMap ??= new RoomMap(); }
    }

    public List<SignalTest> SignalTests()
    {
        lock (_gate) return (_data.SignalTests ??= new()).ToList();
    }

    public void AddSignalTest(SignalTest test)
    {
        lock (_gate)
        {
            (_data.SignalTests ??= new()).Add(test);
            _dirty = true;
        }
        SaveIfDirty();
    }

    public void RemoveSignalTest(SignalTest test)
    {
        lock (_gate)
        {
            _data.SignalTests?.Remove(test);
            _dirty = true;
        }
        SaveIfDirty();
    }

    public void ClearSignalTests()
    {
        lock (_gate)
        {
            _data.SignalTests?.Clear();
            _dirty = true;
        }
        SaveIfDirty();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private readonly string _path;
    private StoreData _data = new();
    private bool _dirty;

    public Store()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "Padglow");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "pads.json");

        // The app used to be called padwatch: bring its saved controllers along once.
        var legacy = Path.Combine(appData, "padwatch", "pads.json");
        if (!File.Exists(_path) && File.Exists(legacy))
        {
            try { File.Copy(legacy, _path); } catch (IOException) { }
        }
        Load();
    }

    public string FilePath => _path;

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            _data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(_path), JsonOptions) ?? new StoreData();
        }
        catch (Exception)
        {
            // Keep the unreadable file for reference and start fresh rather than crash.
            try { File.Copy(_path, _path + ".broken", overwrite: true); } catch (IOException) { }
            _data = new StoreData();
        }
        _data.Pads = new Dictionary<string, PadRecord>(_data.Pads, StringComparer.OrdinalIgnoreCase);
        _data.Settings ??= new AppSettings();
        if (_data.Settings.ScoreScale < 2)
        {
            // Rescore saved measurements with the game-feel scale (spikes weren't recorded back then).
            foreach (var cell in _data.RoomMap?.Cells ?? new())
                if (cell.Score > 0) cell.Score = new LinkQuality(cell.LatencyMs, 0, cell.LossPercent).Score;
            foreach (var result in (_data.SignalTests ?? new()).SelectMany(t => t.Results))
                if (!result.Dropped) result.Score = new LinkQuality(result.LatencyMs, result.JitterMs, result.LossPercent).Score;
            _data.Settings.ScoreScale = 2;
            _dirty = true;
        }
        foreach (var record in _data.Pads.Values)
        {
            int old = Array.IndexOf(OldPalette, record.Color);
            if (old >= 0) record.Color = Palette[old].ToArgb();
        }
    }

    public List<KeyValuePair<string, PadRecord>> All()
    {
        lock (_gate) return _data.Pads.ToList();
    }

    public PadRecord GetOrCreate(string id, string model)
    {
        lock (_gate)
        {
            if (_data.Pads.TryGetValue(id, out var existing)) return existing;
            var used = _data.Pads.Values.Select(p => p.Slot).ToHashSet();
            int slot = 1;
            while (used.Contains(slot)) slot++;
            var record = new PadRecord
            {
                Name = $"Pad {slot}",
                Slot = slot,
                Color = Palette[(slot - 1) % Palette.Length].ToArgb(),
                Model = model,
            };
            _data.Pads[id] = record;
            _dirty = true;
            return record;
        }
    }

    public void Forget(string id)
    {
        lock (_gate)
        {
            _data.Pads.Remove(id);
            _dirty = true;
        }
        SaveIfDirty();
    }

    public void MarkDirty()
    {
        lock (_gate) _dirty = true;
    }

    public void SaveIfDirty()
    {
        string json;
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            json = JsonSerializer.Serialize(_data, JsonOptions);
        }
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _path, overwrite: true);
        }
        catch (IOException)
        {
            MarkDirty(); // try again next time
        }
    }
}
