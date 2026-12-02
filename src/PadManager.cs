using System.Text.RegularExpressions;

namespace Padglow;

/// <summary>What the window needs from the controller layer (real scanner, or demo data for previews).</summary>
internal interface IPadSource
{
    List<PadState> Snapshot();
    string? Problem { get; }
    void Forget(string id);
    /// <summary>Buzz the controller and flash its light so you can tell which one it is.</summary>
    void Identify(string id);
}

/// <summary>Finds DualSense controllers every two seconds and keeps one reader per connected pad.</summary>
internal sealed class PadManager : IPadSource, IDisposable
{
    /// <summary>Re-send the light colour this often, in case another app (e.g. DS4Windows) changed it.</summary>
    private static readonly TimeSpan LightsRefresh = TimeSpan.FromSeconds(10);

    // USB paths look like  ...vid_054c&pid_0ce6...   Bluetooth: ..._vid&0002054c_pid&0ce6...
    private static readonly Regex SonyPadPath = new(@"vid[_&](?:0002)?054c[_&]pid[_&](0ce6|0df2)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Store _store;
    private readonly object _gate = new();
    private readonly Dictionary<string, PadState> _pads = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PadReader> _readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Thread _scanner;
    private volatile bool _stopping;

    public PadManager(Store store)
    {
        _store = store;
        foreach (var (id, record) in store.All())
            _pads[id] = new PadState(id, record);
        _scanner = new Thread(ScanLoop) { IsBackground = true, Name = "padglow-scan" };
    }

    /// <summary>Set when a pad exists but another app holds it exclusively.</summary>
    public string? Problem { get; private set; }

    public void Start() => _scanner.Start();

    public List<PadState> Snapshot()
    {
        lock (_gate) return _pads.Values.ToList();
    }

    /// <summary>Filled by <see cref="ScanOnce"/> when diagnostics are on (--dump).</summary>
    public List<string>? Diagnostics { get; set; }

    public void ScanOnce()
    {
        List<string> paths;
        try { paths = Hid.EnumeratePaths(); }
        catch (Exception) { return; }

        string? problem = null;
        foreach (var path in paths)
        {
            var match = SonyPadPath.Match(path);
            if (!match.Success) continue;
            lock (_gate)
            {
                if (_readers.ContainsKey(path)) continue;
            }

            bool edge = match.Groups[1].Value.Equals("0df2", StringComparison.OrdinalIgnoreCase);
            var reader = PadReader.TryOpen(path, edge, out var openProblem, Diagnostics);
            if (reader is null)
            {
                problem ??= openProblem;
                continue;
            }
            Diagnostics?.Add($"  -> opened as {reader.Id} ({reader.Link})");

            PadState state;
            lock (_gate)
            {
                if (!_pads.TryGetValue(reader.Id, out state!))
                {
                    state = new PadState(reader.Id, _store.GetOrCreate(reader.Id, reader.Model));
                    _pads[reader.Id] = state;
                }
                _readers[path] = reader;
            }
            state.Model = reader.Model;
            state.Record.Model = reader.Model;
            reader.Start(state, OnReaderEnded);
        }
        Problem = problem;
    }

    private void ScanLoop()
    {
        for (int tick = 0; !_stopping; tick++)
        {
            if (tick % 20 == 0) ScanOnce();      // every 2 s
            if (tick % 3 == 0) SyncLights();     // every 300 ms, so colour changes feel instant
            Thread.Sleep(100);
        }
    }

    /// <summary>Asks each connected pad to show its padglow colour and player number.</summary>
    public void SyncLights(bool force = false)
    {
        if (!_store.Settings.SyncLights) return;
        List<PadReader> readers;
        lock (_gate) readers = _readers.Values.ToList();
        var now = DateTime.UtcNow;
        foreach (var reader in readers)
        {
            if (reader.State is not { } state) continue;
            var wanted = (state.Record.Color, state.Record.ShownLights);
            if (force || reader.LightsSent != wanted || now - reader.LightsSentUtc > LightsRefresh)
                reader.RequestLights(state.Record.Color, state.Record.ShownLights);
        }
    }

    public void Identify(string id)
    {
        List<PadReader> readers;
        lock (_gate) readers = _readers.Values.Where(r => r.State?.Id == id).ToList();
        foreach (var reader in readers) reader.Identify();
    }

    /// <summary>Light status per controller id, for diagnostics.</summary>
    public List<string> LightsReport()
    {
        List<PadReader> readers;
        lock (_gate) readers = _readers.Values.ToList();
        return readers.Select(r => $"{r.Id} {r.Link}: sent={r.LightsSent?.ToString() ?? "no"} error={r.LightsError ?? "none"}").ToList();
    }

    private void OnReaderEnded(PadReader reader)
    {
        lock (_gate) _readers.Remove(reader.Path);
        _store.MarkDirty();
    }

    /// <summary>Removes a controller that is not connected from the list and the saved names.</summary>
    public void Forget(string id)
    {
        lock (_gate)
        {
            if (_pads.TryGetValue(id, out var state) && state.Connected) return;
            _pads.Remove(id);
        }
        _store.Forget(id);
    }

    public void Dispose()
    {
        _stopping = true;
        List<PadReader> readers;
        lock (_gate) readers = _readers.Values.ToList();
        foreach (var reader in readers) reader.Dispose();
    }
}
