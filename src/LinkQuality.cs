using System.Diagnostics;

namespace Padglow;

/// <summary>
/// How well a controller's connection is doing. True button-to-game latency can't be measured from the PC,
/// but these three numbers are what make a controller feel responsive or laggy:
/// how often it reports (interval), how evenly (jitter), and how many reports never arrive (loss).
/// </summary>
public sealed record LinkQuality(double IntervalMs, double JitterMs, double LossPercent)
{
    public double RatePerSecond => IntervalMs > 0 ? 1000.0 / IntervalMs : 0;

    /// <summary>0 = steady, 1 = a bit choppy, 2 = choppy.</summary>
    public int Level =>
        LossPercent >= 5 || JitterMs > 10 || IntervalMs > 16 ? 2
        : LossPercent >= 1 || JitterMs > 4 || IntervalMs > 8 ? 1
        : 0;

    public string Word => Level switch { 0 => "steady", 1 => "a bit choppy", _ => "choppy" };

    /// <summary>
    /// Signal score out of 100: a healthy DualSense (~4 ms, even timing, nothing lost) scores ~100.
    /// Slower updates, uneven timing and lost updates take points off; lost updates hurt most.
    /// </summary>
    public double Score => Math.Clamp(
        100 - Math.Max(0, IntervalMs - 4.5) * 6 - Math.Max(0, JitterMs - 1.5) * 4 - LossPercent * 8, 0, 100);

    /// <summary>0 good (85+), 1 okay (60+), 2 poor.</summary>
    public static int ScoreLevel(double score) => score >= 85 ? 0 : score >= 60 ? 1 : 2;

    /// <summary>Same idea as DS4Windows' "latency": the time between the controller's input reports.</summary>
    public string Short => $"{IntervalMs:0.0} ms latency · {Word}";

    public string Details =>
        $"Latency: {IntervalMs:0.0} ms between updates ({RatePerSecond:0} per second)\n" +
        $"Jitter: {JitterMs:0.0} ms (how uneven the updates are)\n" +
        $"Lost updates: {LossPercent:0.0}%\n" +
        "Like other controller apps, this is the time between the controller's reports, not the full\n" +
        "button-to-screen delay. Lower and steadier is better; distance, walls and Wi-Fi can make Bluetooth choppy.";
}

/// <summary>Collects report timing and sequence numbers on a reader thread; publishes a <see cref="LinkQuality"/> every 2 s.</summary>
internal sealed class LinkQualityMeter
{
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
        for (int i = 0; i < _count; i++) mean += _intervals[i];
        mean /= _count;
        double variance = 0;
        for (int i = 0; i < _count; i++) variance += (_intervals[i] - mean) * (_intervals[i] - mean);
        double jitter = Math.Sqrt(variance / _count);

        double loss = 100.0 * _lost / Math.Max(1, _received + _lost);
        _lossSmoothed = _lossSmoothed is double old ? old * 0.6 + loss * 0.4 : loss;

        _windowStart = now;
        _received = 0;
        _lost = 0;
        return new LinkQuality(mean, jitter, _lossSmoothed.Value);
    }
}
