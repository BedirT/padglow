using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Padglow;

/// <summary>One controller in the signal test: seat label, live latency graph and live score.</summary>
public sealed class SignalPadViewModel : Observable
{
    private const int HistoryLength = 60; // one sample a second
    private const double GraphWidth = 190, GraphHeight = 44, GraphMaxMs = 20;

    private readonly List<double> _history = new();
    private PointCollection _graph = new();
    private string _scoreText = "–", _liveText = "measuring…";
    private int _level = -1;

    internal SignalPadViewModel(PadState state)
    {
        State = state;
        Pad = new PadViewModel(state, () => { });
    }

    internal PadState State { get; }
    internal Action? SeatChanged { get; set; }
    public string Id => State.Id;
    public PadViewModel Pad { get; }

    public string Seat
    {
        get => State.Record.Seat;
        set
        {
            State.Record.Seat = value ?? "";
            Raise();
            SeatChanged?.Invoke();
        }
    }

    public PointCollection Graph { get => _graph; private set => Set(ref _graph, value); }
    public string ScoreText { get => _scoreText; private set => Set(ref _scoreText, value); }
    public string LiveText { get => _liveText; private set => Set(ref _liveText, value); }
    public int Level { get => _level; private set => Set(ref _level, value); }

    internal void Sample(DateTime now)
    {
        Pad.Update(State, now);
        if (!State.Connected)
        {
            ScoreText = "–";
            LiveText = "off";
            Level = -1;
            return;
        }
        if (State.Quality is not { } q)
        {
            LiveText = "measuring…";
            return;
        }

        _history.Add(q.IntervalMs);
        if (_history.Count > HistoryLength) _history.RemoveAt(0);
        var points = new PointCollection();
        double step = GraphWidth / (HistoryLength - 1);
        for (int i = 0; i < _history.Count; i++)
        {
            double x = GraphWidth - (_history.Count - 1 - i) * step;
            double y = GraphHeight - Math.Min(_history[i], GraphMaxMs) / GraphMaxMs * (GraphHeight - 4);
            points.Add(new Point(x, Math.Clamp(y, 2, GraphHeight - 2)));
        }
        points.Freeze();
        Graph = points;

        ScoreText = q.Score.ToString("0");
        Level = LinkQuality.ScoreLevel(q.Score);
        LiveText = $"{q.IntervalMs:0.0} ms · {q.LossPercent:0.#}% lost";
    }
}

/// <summary>
/// "Where should the antenna go?" Each round measures every connected controller for 30 s with the antenna
/// in one spot. Rounds are ranked; a spot is scored by its average seat, weighted towards its weakest seat.
/// </summary>
public partial class SignalTestWindow : Window
{
    private const int TestSeconds = 30;

    private readonly IPadSource _source;
    private readonly Store _store;
    private readonly List<SignalTest>? _demoResults;
    private readonly ObservableCollection<SignalPadViewModel> _pads = new();
    private readonly DispatcherTimer _timer;
    private Dictionary<string, List<LinkQuality?>>? _samples;
    private DateTime _testStartUtc;
    private string _testSpot = "";

    internal SignalTestWindow(IPadSource source, Store store, List<SignalTest>? demoResults = null, RoomMap? demoMap = null)
    {
        _source = source;
        _store = store;
        _demoResults = demoResults;
        InitializeComponent();
        PadList.ItemsSource = _pads;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _store.MarkDirty();
            _store.SaveIfDirty();
        };
        Tick();
        RenderResults();
        InitMap(demoMap);
    }

    /// <summary>Preview helper: show some live history right away.</summary>
    internal void WarmUpForPreview()
    {
        for (int i = 0; i < 40; i++) Tick();
    }

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var connected = _source.Snapshot().Where(p => p.Connected).OrderBy(p => p.Record.Slot).ToList();

        // Keep pads that disconnect during a test visible, so you can see what happened.
        for (int i = _pads.Count - 1; i >= 0; i--)
            if (!connected.Any(p => p.Id == _pads[i].Id)
                && (_samples is null || !_samples.ContainsKey(_pads[i].Id))
                && (_mapSamples is null || !_mapSamples.ContainsKey(_pads[i].Id)))
                _pads.RemoveAt(i);
        foreach (var state in connected)
            if (!_pads.Any(p => p.Id == state.Id))
                _pads.Add(new SignalPadViewModel(state) { SeatChanged = _store.MarkDirty });

        foreach (var pad in _pads) pad.Sample(now);
        NoPads.Visibility = _pads.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_samples is not null) CollectTestSample(now);
        if (MapGrid.Children.Count > 0)
        {
            RenderChips();
            if (_mapSamples is not null) CollectMapSample(now);
        }
    }

    // ---- Running a test ------------------------------------------------------------------

    private void SpotBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _samples is null) Test_Click(sender, e);
    }

    private void Glyph_Click(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SignalPadViewModel pad) _source.Identify(pad.Id);
    }

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_samples is not null)
        {
            // Cancel the running test; nothing is saved.
            _samples = null;
            ProgressFill.Width = 0;
            ProgressTrack.Visibility = Visibility.Collapsed;
            TestButton.Content = "Test this spot (30 s)";
            SpotBox.IsEnabled = true;
            StatusText.Text = "Cancelled. Nothing was saved.";
            return;
        }
        var pads = _pads.Where(p => p.State.Connected).ToList();
        if (pads.Count == 0)
        {
            StatusText.Text = "Turn on at least one controller first.";
            return;
        }
        int round = (_demoResults ?? _store.SignalTests()).Count + 1;
        _testSpot = string.IsNullOrWhiteSpace(SpotBox.Text) ? $"Spot {round}" : SpotBox.Text.Trim();
        _samples = pads.ToDictionary(p => p.Id, _ => new List<LinkQuality?>());
        _testStartUtc = DateTime.UtcNow;
        TestButton.Content = "Cancel";
        ProgressTrack.Visibility = Visibility.Visible;
        SpotBox.IsEnabled = false;
        _store.SaveIfDirty(); // seat labels
        StatusText.Text = $"Testing \"{_testSpot}\"… keep the controllers where they are.";
    }

    private void CollectTestSample(DateTime now)
    {
        foreach (var (id, list) in _samples!)
        {
            var pad = _pads.FirstOrDefault(p => p.Id == id);
            list.Add(pad is { State.Connected: true } ? pad.State.Quality : null);
        }

        double elapsed = (now - _testStartUtc).TotalSeconds;
        ProgressFill.Width = Math.Min(1, elapsed / TestSeconds) * ((FrameworkElement)ProgressFill.Parent).ActualWidth;
        int left = Math.Max(0, TestSeconds - (int)elapsed);
        StatusText.Text = $"Testing \"{_testSpot}\"… {left} s left. Keep the controllers where they are.";
        if (elapsed >= TestSeconds) FinishTest();
    }

    private void FinishTest()
    {
        var test = new SignalTest { Spot = _testSpot, TimeUtc = DateTime.UtcNow };
        foreach (var (id, list) in _samples!)
        {
            var pad = _pads.FirstOrDefault(p => p.Id == id);
            var valid = list.OfType<LinkQuality>().ToList();
            bool dropped = valid.Count < list.Count / 2;
            test.Results.Add(new SignalResult
            {
                PadId = id,
                PadName = pad?.Pad.Name ?? id,
                Seat = pad?.Seat ?? "",
                Dropped = dropped,
                Score = dropped || valid.Count == 0 ? 0 : valid.Average(q => q.Score),
                LatencyMs = valid.Count == 0 ? 0 : valid.Average(q => q.IntervalMs),
                JitterMs = valid.Count == 0 ? 0 : valid.Average(q => q.JitterMs),
                LossPercent = valid.Count == 0 ? 100 : valid.Average(q => q.LossPercent),
            });
        }
        if (_demoResults is not null) _demoResults.Add(test);
        else _store.AddSignalTest(test);

        _samples = null;
        ProgressFill.Width = 0;
        ProgressTrack.Visibility = Visibility.Collapsed;
        TestButton.Content = "Test this spot (30 s)";
        SpotBox.IsEnabled = true;
        SpotBox.Text = "";
        StatusText.Text = $"Done: \"{test.Spot}\" scored {test.Overall:0}. Move the antenna, name the new spot and test again.";
        RenderResults();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Clear all signal test results?", "Padglow", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        if (_demoResults is not null) _demoResults.Clear();
        else _store.ClearSignalTests();
        RenderResults();
    }

    // ---- Results table -------------------------------------------------------------------

    private void RenderResults()
    {
        var tests = (_demoResults ?? _store.SignalTests()).OrderByDescending(t => t.Overall).ToList();
        ClearButton.Visibility = tests.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (tests.Count == 0)
        {
            ResultsHost.Content = Text("No tests yet. Your antenna spots will be ranked here, best first.", 13, secondary: true);
            return;
        }

        // One column per controller that appears in any test, labelled by its seat (or name).
        var columns = tests.SelectMany(t => t.Results)
            .GroupBy(r => r.PadId)
            .Select(g => g.OrderByDescending(r => r.Seat.Length > 0).First())
            .ToList();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var _ in columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

        // Header
        grid.RowDefinitions.Add(new RowDefinition());
        Place(grid, Text("Antenna spot", 12, secondary: true, margin: new Thickness(12, 0, 0, 6)), 0, 0);
        for (int c = 0; c < columns.Count; c++)
        {
            var head = new StackPanel { Margin = new Thickness(0, 0, 8, 6), HorizontalAlignment = HorizontalAlignment.Right };
            head.Children.Add(Text(columns[c].Seat.Length > 0 ? columns[c].Seat : columns[c].PadName, 12, bold: true, right: true));
            if (columns[c].Seat.Length > 0) head.Children.Add(Text(columns[c].PadName, 11, secondary: true, right: true));
            Place(grid, head, 0, c + 1);
        }
        Place(grid, Text("Overall", 12, bold: true, right: true, margin: new Thickness(0, 0, 8, 6)), 0, columns.Count + 1);

        for (int r = 0; r < tests.Count; r++)
        {
            var test = tests[r];
            int row = r + 1;
            grid.RowDefinitions.Add(new RowDefinition());
            bool best = r == 0 && tests.Count > 1;

            var band = new Border { CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 2, 0, 2) };
            band.SetResourceReference(Border.BackgroundProperty, best ? "SurfaceBrush" : "HoverFillBrush");
            if (best)
            {
                band.BorderThickness = new Thickness(1.5);
                band.SetResourceReference(Border.BorderBrushProperty, "FullBrush");
            }
            Grid.SetRow(band, row);
            Grid.SetColumnSpan(band, columns.Count + 3);
            grid.Children.Add(band);

            var name = new StackPanel { Margin = new Thickness(12, 9, 8, 9), VerticalAlignment = VerticalAlignment.Center };
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Text(test.Spot, 13.5, bold: true));
            if (best)
            {
                var badge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0) };
                badge.SetResourceReference(Border.BackgroundProperty, "FullBrush");
                var badgeText = Text("Best spot", 11, bold: true);
                badgeText.Foreground = Brushes.White;
                badge.Child = badgeText;
                title.Children.Add(badge);
            }
            name.Children.Add(title);
            name.Children.Add(Text(test.TimeUtc.ToLocalTime().ToString("d MMM, HH:mm"), 11, secondary: true));
            Place(grid, name, row, 0);

            for (int c = 0; c < columns.Count; c++)
            {
                var result = test.Results.FirstOrDefault(x => x.PadId == columns[c].PadId);
                var cell = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                if (result is null)
                {
                    cell.Children.Add(Text("–", 13, secondary: true, right: true));
                }
                else
                {
                    cell.Children.Add(ScoreText(result.Score, 17, result.Dropped ? "dropped" : null));
                    cell.Children.Add(Text(result.Dropped ? "disconnected" : $"{result.LatencyMs:0.0} ms · {result.LossPercent:0.#}%",
                        11, secondary: true, right: true));
                    cell.ToolTip = $"{result.PadName}{(result.Seat.Length > 0 ? " · " + result.Seat : "")}\n" +
                                   $"Latency {result.LatencyMs:0.0} ms, jitter {result.JitterMs:0.0} ms, lost {result.LossPercent:0.#}%";
                }
                Place(grid, cell, row, c + 1);
            }

            var overall = ScoreText(test.Overall, 20, null);
            overall.Margin = new Thickness(0, 0, 8, 0);
            overall.VerticalAlignment = VerticalAlignment.Center;
            Place(grid, overall, row, columns.Count + 1);

            var remove = new Button { Content = "", ToolTip = "Remove this result", VerticalAlignment = VerticalAlignment.Center };
            remove.SetResourceReference(StyleProperty, "IconButton");
            remove.Width = 26;
            remove.Height = 26;
            remove.FontSize = 10;
            remove.Click += (_, _) =>
            {
                if (_demoResults is not null) _demoResults.Remove(test);
                else _store.RemoveSignalTest(test);
                RenderResults();
            };
            Place(grid, remove, row, columns.Count + 2);
        }

        var panel = new StackPanel();
        panel.Children.Add(grid);
        if (tests.Count > 1)
            panel.Children.Add(Text($"Put the antenna at \"{tests[0].Spot}\". It scored best overall, counting the weakest seat extra.",
                12.5, secondary: true, margin: new Thickness(4, 10, 0, 0)));
        ResultsHost.Content = panel;
    }

    private static void Place(Grid grid, UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private TextBlock ScoreText(double score, double size, string? note)
    {
        var block = Text(note is null ? score.ToString("0") : "0", size, bold: true, right: true);
        block.FontFamily = (FontFamily)FindResource("DisplayFont");
        block.SetResourceReference(TextBlock.ForegroundProperty, LinkQuality.ScoreLevel(score) switch
        {
            0 => "FullBrush",
            1 => "ChargingBrush",
            _ => "LowBrush",
        });
        return block;
    }

    private static TextBlock Text(string text, double size, bool bold = false, bool secondary = false, bool right = false,
        Thickness margin = default)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = right ? TextAlignment.Right : TextAlignment.Left,
            Margin = margin,
        };
        if (secondary) block.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        return block;
    }
}
