using System.Diagnostics;

namespace Padglow;

/// <summary>
/// How well a controller's connection is doing. True button-to-game latency can't be measured from the PC,
/// but these are what make a controller feel responsive or laggy: how often it reports (interval), how
/// evenly (jitter), how many reports never arrive (loss), and how often there's a noticeable hiccup (spikes).
/// </summary>
/// <param name="SpikePercent">Share of gaps between updates longer than <see cref="LinkQualityMeter.SpikeMs"/>.</param>
public sealed record LinkQuality(double IntervalMs, double JitterMs, double LossPercent, double SpikePercent = 0)
{
    public double RatePerSecond => IntervalMs > 0 ? 1000.0 / IntervalMs : 0;

    /// <summary>0 = steady, 1 = a bit choppy, 2 = choppy. Tuned for game feel, not lab numbers.</summary>
    public int Level => ScoreLevel(Score);

    public string Word => Level switch { 0 => "steady", 1 => "a bit choppy", _ => "choppy" };

    /// <summary>
    /// Signal score out of 100, tuned for what you can feel in a game. A frame at 60 fps is 16.7 ms, so
    /// updates every 4–10 ms (normal when several controllers share one Bluetooth chip) score full marks.
    /// Points come off for slow updates beyond ~10 ms, very uneven timing, lost updates and lag spikes,
    /// which are the things that actually feel bad.
    /// </summary>
    public double Score => Math.Clamp(
        100
        - Math.Max(0, IntervalMs - 10) * 4      // slower than ~100 updates a second
        - Math.Max(0, JitterMs - 12) * 2        // very uneven timing
        - LossPercent * 8                       // updates that never arrive
        - SpikePercent * 12,                    // hiccups over 30 ms
        0, 100);

    /// <summary>0 good (80+), 1 okay (55+), 2 poor.</summary>
    public static int ScoreLevel(double score) => score >= 80 ? 0 : score >= 55 ? 1 : 2;

    /// <summary>Same idea as DS4Windows' "latency": the time between the controller's input reports.</summary>
    public string Short => $"{IntervalMs:0.0} ms latency · {Word}";

    public string Details =>
        $"Latency: {IntervalMs:0.0} ms between updates ({RatePerSecond:0} per second)\n" +
        $"Jitter: {JitterMs:0.0} ms (how uneven the updates are)\n" +
        $"Lost updates: {LossPercent:0.0}%\n" +
        $"Lag spikes (gaps over {LinkQualityMeter.SpikeMs} ms): {SpikePercent:0.0}%\n" +
        "Up to about 10 ms is fine for any game (a frame is 16.7 ms). Lost updates and lag spikes are what you feel.\n" +
        "With several controllers (or Bluetooth audio) on one PC, each controller updates a bit less often. That's normal.";
}

/// <summary>Collects report timing and sequence numbers on a reader thread; publishes a <see cref="LinkQuality"/> every second.</summary>
internal sealed class LinkQualityMeter
{
    /// <summary>A gap between updates this long is a noticeable hiccup.</summary>
    public const int SpikeMs = 30;

    private const int Window = 512;
    private static readonly long PublishEvery = Stopwatch.Frequency; // once a second (signal test graphs)

    private readonly double[] _intervals = new double[Window];
    private int _count, _next;
    private long _lastTicks, _windowStart;
    private int? _lastSeq;
    private int _received, _lost;
    private double? _lossSmoothed;

    /// <summary>Call for each full input report. Returns a new measurement when one is due, else null.</summary>
    public LinkQuality? Add(byte sequence)
    {
        long now = Stopwatch.GetTimestamp();
        if (_windowStart == 0) _windowStart = now;

        if (_lastTicks != 0)
        {
            double ms = (now - _lastTicks) * 1000.0 / Stopwatch.Frequency;
            if (ms < 500) // ignore pauses (e.g. the pad just reconnected)
            {
                _intervals[_next] = ms;
                _next = (_next + 1) % Window;
                if (_count < Window) _count++;
            }
        }
        _lastTicks = now;

        if (_lastSeq is int previous)
        {
            int gap = ((sequence - previous) & 0xFF) - 1; // 8-bit counter, wraps at 255
            if (gap is > 0 and < 64) _lost += gap;
        }
        _lastSeq = sequence;
        _received++;

        if (now - _windowStart < PublishEvery || _count < 20) return null;

        double mean = 0;
        int spikes = 0;
        for (int i = 0; i < _count; i++)
        {
            mean += _intervals[i];
            if (_intervals[i] > SpikeMs) spikes++;
        }
        mean /= _count;
        double variance = 0;
        for (int i = 0; i < _count; i++) variance += (_intervals[i] - mean) * (_intervals[i] - mean);
        double jitter = Math.Sqrt(variance / _count);

        double loss = 100.0 * _lost / Math.Max(1, _received + _lost);
        _lossSmoothed = _lossSmoothed is double old ? old * 0.6 + loss * 0.4 : loss;

        _windowStart = now;
        _received = 0;
        _lost = 0;
        return new LinkQuality(mean, jitter, _lossSmoothed.Value, 100.0 * spikes / _count);
    }
}
