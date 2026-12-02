using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Padglow;

/// <summary>
/// Room map: the grid is the room. Mark the antenna's square, place controllers on squares, measure 15 s,
/// and each square gets coloured by its signal score. Unmeasured squares are estimated from nearby ones
/// (inverse-distance weighting), so a rough heat map appears after a few rounds.
/// </summary>
public partial class SignalTestWindow
{
    private const int MapSeconds = 15;
    private const string Antenna = "antenna";

    private RoomMap? _demoMap;
    private string? _placing;
    private readonly Dictionary<string, (int Col, int Row)> _placed = new();
    private Dictionary<string, List<LinkQuality?>>? _mapSamples;
    private DateTime _mapStartUtc;
    private string _chipsKey = "";

    private RoomMap Map => _demoMap ?? _store.RoomMap;

    private void InitMap(RoomMap? demoMap)
    {
        _demoMap = demoMap;
        MapGrid.Columns = Map.Columns;
        MapGrid.Rows = Map.Rows;
        for (int r = 0; r < Map.Rows; r++)
            for (int c = 0; c < Map.Columns; c++)
            {
                var cell = new Button { Style = (Style)FindResource("MapCell"), Tag = (c, r) };
                cell.Click += Cell_Click;
                cell.MouseRightButtonUp += Cell_RightClick;
                MapGrid.Children.Add(cell);
            }
        // Bring back where the controllers were placed last time, so "Measure again" works after reopening.
        foreach (var (id, at) in Map.Placed ??= new())
            if (at is { Length: 2 }) _placed[id] = (at[0], at[1]);
        if (_placed.Count > 0) MeasureButton.Content = "Measure again (15 s)";
        MapStatus.Text = Map.AntennaCol < 0 ? "Pick Antenna, then click the square where your antenna is."
            : _placed.Count == 0 ? "Pick a controller (it buzzes), then click the square where it is."
            : "Press Measure again, or move the controllers and click their new squares first.";

        if (Map.AntennaCol < 0) _placing = Antenna;
        RenderChips();
        RenderMap();
    }

    internal void ShowMapTab() => Tab_Click(MapTab, new RoutedEventArgs());

    public static readonly DependencyProperty ShowSeatsProperty =
        DependencyProperty.Register(nameof(ShowSeats), typeof(bool), typeof(SignalTestWindow), new PropertyMetadata(false));

    /// <summary>Seat labels only matter when comparing antenna spots; hidden on the room map.</summary>
    public bool ShowSeats
    {
        get => (bool)GetValue(ShowSeatsProperty);
        set => SetValue(ShowSeatsProperty, value);
    }

    internal void ShowSpotsTab() => Tab_Click(SpotsTab, new RoutedEventArgs());

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        bool map = ReferenceEquals(sender, MapTab);
        ShowSeats = !map;
        MapTab.IsChecked = map;
        SpotsTab.IsChecked = !map;
        MapPanel.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        SpotsPanel.Visibility = map ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SaveMap()
    {
        Map.Placed = _placed.ToDictionary(p => p.Key, p => new[] { p.Value.Col, p.Value.Row });
        if (_demoMap is not null) return;
        _store.MarkDirty();
        _store.SaveIfDirty();
    }

    // ---- Choosing what to place ----------------------------------------------------------

    private void RenderChips(bool force = false)
    {
        var pads = _pads.Where(p => p.State.Connected).ToList();
        string key = string.Join(",", pads.Select(p => p.Id)) + "|" + _placing + "|" + string.Join(",", _placed.Keys);
        if (!force && key == _chipsKey) return;
        _chipsKey = key;

        ChipsPanel.Children.Clear();
        var antenna = Chip(Antenna, null, "Antenna" + (Map.AntennaCol >= 0 ? " ✓" : ""), "");
        ChipsPanel.Children.Add(antenna);
        foreach (var pad in pads)
            ChipsPanel.Children.Add(Chip(pad.Id, pad.Pad, pad.Pad.Name + (_placed.ContainsKey(pad.Id) ? " ✓" : ""), null));
        if (pads.Count == 0)
            ChipsPanel.Children.Add(new TextBlock
            {
                Text = "Turn on controllers to place them.",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                FontSize = 12.5,
            });
    }

    private ToggleButton Chip(string id, PadViewModel? pad, string label, string? glyph)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (pad is not null)
            content.Children.Add(new ContentPresenter
            {
                Content = pad,
                ContentTemplate = (DataTemplate)FindResource("PadGlyph"),
                Width = 26, Height = 17, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
            });
        if (glyph is not null)
            content.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13,
                Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center,
            });
        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });

        var chip = new ToggleButton
        {
            Content = content,
            Style = (Style)FindResource("TabToggle"),
            IsChecked = _placing == id,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(12, 5, 14, 5),
        };
        chip.Click += (_, _) =>
        {
            _placing = _placing == id ? null : id;
            if (_placing == id && id != Antenna) _source.Identify(id); // buzz + flash: "this one"
            RenderChips(force: true);
            MapStatus.Text = _placing is null ? "Pick Antenna or a controller, then click a square."
                : _placing == Antenna ? "Click the square where your antenna is."
                : $"Click the square where {pad?.Name} is.";
        };
        return chip;
    }

    // ---- Placing -------------------------------------------------------------------------

    private void Cell_Click(object sender, RoutedEventArgs e)
    {
        if (_mapSamples is not null) return;
        if (_placing is null)
        {
            MapStatus.Text = "Pick Antenna or a controller first, then click its square.";
            return;
        }
        var (col, row) = ((int, int))((FrameworkElement)sender).Tag;

        if (_placing == Antenna)
        {
            Map.AntennaCol = col;
            Map.AntennaRow = row;
            SaveMap();
        }
        else
        {
            foreach (var other in _placed.Where(p => p.Value == (col, row)).Select(p => p.Key).ToList())
                _placed.Remove(other);
            _placed[_placing] = (col, row);
            SaveMap();
        }

        // Move on to the next controller that hasn't been placed yet.
        var next = _pads.FirstOrDefault(p => p.State.Connected && !_placed.ContainsKey(p.Id));
        _placing = next?.Id;
        MapStatus.Text = next is not null
            ? $"Now click the square where {next.Pad.Name} is."
            : "All set. Press Measure when the controllers are in place.";
        RenderChips(force: true);
        RenderMap();
    }

    // ---- Measuring -----------------------------------------------------------------------

    /// <summary>Right-click: forget this square's measurement and any controller placed on it.</summary>
    private void Cell_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_mapSamples is not null) return;
        var (col, row) = ((int, int))((FrameworkElement)sender).Tag;
        int removed = Map.Cells.RemoveAll(c => c.Col == col && c.Row == row);
        foreach (var id in _placed.Where(p => p.Value == (col, row)).Select(p => p.Key).ToList()) _placed.Remove(id);
        SaveMap();
        MapStatus.Text = $"Cleared {SquareName(col, row)}.";
        RenderChips(force: true);
        RenderMap();
        e.Handled = true;
    }

    private static string SquareName(int col, int row) => $"{(char)('A' + col)}{row + 1}";

    private void CancelMapMeasurement()
    {
        _mapSamples = null;
        MapProgressFill.Width = 0;
        MapProgressTrack.Visibility = Visibility.Collapsed;
        MeasureButton.Content = "Measure placed controllers (15 s)";
        MapStatus.Text = "Cancelled. Nothing was saved.";
    }

    private void Measure_Click(object sender, RoutedEventArgs e)
    {
        if (_mapSamples is not null)
        {
            CancelMapMeasurement();
            return;
        }
        var placed = _placed.Keys.Where(id => _pads.Any(p => p.Id == id && p.State.Connected)).ToList();
        if (placed.Count == 0)
        {
            // Nothing placed (or the placed controllers are off): start the placing flow for them.
            var first = _pads.FirstOrDefault(p => p.State.Connected);
            _placing = first?.Id;
            if (first is not null) _source.Identify(first.Id);
            MapStatus.SetResourceReference(TextBlock.ForegroundProperty, "LowBrush");
            MapStatus.Text = first is null
                ? "No controllers are on. Turn them on, place them on the map, then measure."
                : $"No controllers are placed yet. {first.Pad.Name} just buzzed: click the square where it is, then the others, then Measure.";
            RenderChips(force: true);
            return;
        }
        MapStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        _mapSamples = placed.ToDictionary(id => id, _ => new List<LinkQuality?>());
        _mapStartUtc = DateTime.UtcNow;
        MeasureButton.Content = "Cancel";
        MapProgressTrack.Visibility = Visibility.Visible;
        MapStatus.Text = $"Measuring {placed.Count} controller{(placed.Count == 1 ? "" : "s")}… keep them where they are.";
    }

    private void CollectMapSample(DateTime now)
    {
        foreach (var (id, list) in _mapSamples!)
        {
            var pad = _pads.FirstOrDefault(p => p.Id == id);
            list.Add(pad is { State.Connected: true } ? pad.State.Quality : null);
        }
        double elapsed = (now - _mapStartUtc).TotalSeconds;
        MapProgressFill.Width = Math.Min(1, elapsed / MapSeconds) * ((FrameworkElement)MapProgressFill.Parent).ActualWidth;
        MapStatus.Text = $"Measuring… {Math.Max(0, MapSeconds - (int)elapsed)} s left. Keep the controllers where they are.";
        if (elapsed >= MapSeconds) FinishMapMeasurement();
    }

    private void FinishMapMeasurement()
    {
        int measured = 0;
        foreach (var (id, list) in _mapSamples!)
        {
            if (!_placed.TryGetValue(id, out var at)) continue;
            var pad = _pads.FirstOrDefault(p => p.Id == id);
            var valid = list.OfType<LinkQuality>().ToList();
            bool dropped = valid.Count < list.Count / 2;
            Map.Cells.RemoveAll(c => c.Col == at.Col && c.Row == at.Row);
            Map.Cells.Add(new RoomMapCell
            {
                Col = at.Col,
                Row = at.Row,
                Score = dropped || valid.Count == 0 ? 0 : valid.Average(q => q.Score),
                LatencyMs = valid.Count == 0 ? 0 : valid.Average(q => q.IntervalMs),
                LossPercent = valid.Count == 0 ? 100 : valid.Average(q => q.LossPercent),
                PadName = pad?.Pad.Name ?? id,
                TimeUtc = DateTime.UtcNow,
            });
            measured++;
        }
        SaveMap();

        _mapSamples = null;
        _placing = null; // placements stay, so "Measure again" re-checks the same squares
        MeasureButton.Content = "Measure again (15 s)";
        MapProgressFill.Width = 0;
        MapProgressTrack.Visibility = Visibility.Collapsed;
        MapStatus.Text = $"Measured {measured} square{(measured == 1 ? "" : "s")}. Measure again to re-check, or move the controllers, " +
                         "pick each one and click its new square. Right-click a square to remove it.";
        RenderChips(force: true);
        RenderMap();
    }

    private void NewMap_Click(object sender, RoutedEventArgs e)
    {
        if (Map.Cells.Count > 0 &&
            MessageBox.Show(this, "Start over? Measured squares will be cleared. The antenna and where the controllers are placed stay.", "Padglow",
                MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        // Measured squares go; placements stay (the controllers are probably still where they were).
        Map.Cells.Clear();
        _mapSamples = null;
        MapProgressFill.Width = 0;
        MapProgressTrack.Visibility = Visibility.Collapsed;
        MeasureButton.Content = _placed.Count > 0 ? "Measure again (15 s)" : "Measure placed controllers (15 s)";
        SaveMap();
        RenderChips(force: true);
        RenderMap();
        MapStatus.Text = _placed.Count > 0 ? "Started over. Press Measure again, or move the controllers first." : "Started over. Place the controllers and measure.";
    }

    // ---- Drawing -------------------------------------------------------------------------

    private void RenderMap()
    {
        var good = (SolidColorBrush)FindResource("FullBrush");
        var okay = (SolidColorBrush)FindResource("ChargingBrush");
        var poor = (SolidColorBrush)FindResource("LowBrush");
        Color LevelColour(double score) => LinkQuality.ScoreLevel(score) switch { 0 => good.Color, 1 => okay.Color, _ => poor.Color };
        var (suggested, suggestion) = Suggest();

        foreach (Button cell in MapGrid.Children)
        {
            var (col, row) = ((int, int))cell.Tag;
            var measured = Map.Cells.FirstOrDefault(c => c.Col == col && c.Row == row);
            bool isAntenna = Map.AntennaCol == col && Map.AntennaRow == row;
            var placedHere = _placed.Where(p => p.Value == (col, row))
                .Select(p => _pads.FirstOrDefault(x => x.Id == p.Key)).OfType<SignalPadViewModel>().FirstOrDefault();

            var content = new Grid();
            cell.BorderThickness = new Thickness(2.5); // constant, so highlighted squares don't shift
            cell.BorderBrush = Brushes.Transparent;
            cell.ToolTip = null;

            if (measured is not null)
            {
                var c = LevelColour(measured.Score);
                cell.Background = new SolidColorBrush(Color.FromArgb(0xE0, c.R, c.G, c.B));
                content.Children.Add(CellText(measured.Score.ToString("0"), 18, Brushes.White, bold: true));
                cell.ToolTip = $"Measured with {measured.PadName}: score {measured.Score:0}\n" +
                               $"{measured.LatencyMs:0.0} ms latency, {measured.LossPercent:0.#}% lost";
            }
            else if (Estimate(col, row) is double estimate)
            {
                var c = LevelColour(estimate);
                cell.Background = new SolidColorBrush(Color.FromArgb(0x45, c.R, c.G, c.B));
                var text = CellText(estimate.ToString("0"), 13, null, bold: false);
                text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                content.Children.Add(text);
                cell.ToolTip = $"Estimate from nearby squares: {estimate:0}";
            }
            else
            {
                cell.SetResourceReference(BackgroundProperty, "HoverFillBrush");
            }

            if (isAntenna)
            {
                cell.BorderThickness = new Thickness(2.5);
                cell.SetResourceReference(BorderBrushProperty, "AccentBrush");
                var icon = CellText("", 15, null, bold: false);
                icon.FontFamily = (FontFamily)FindResource("IconFont");
                icon.VerticalAlignment = VerticalAlignment.Top;
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                icon.Margin = new Thickness(5, 4, 0, 0);
                icon.SetResourceReference(TextBlock.ForegroundProperty, measured is null ? "TextPrimaryBrush" : "AccentTextBrush");
                if (measured is not null) icon.Foreground = Brushes.White;
                content.Children.Add(icon);
                cell.ToolTip = (cell.ToolTip is string t ? t + "\n" : "") + "Antenna";
            }

            if (placedHere is not null)
            {
                cell.BorderThickness = new Thickness(2.5);
                cell.BorderBrush = placedHere.Pad.IdentityBrush;
                content.Children.Add(new ContentPresenter
                {
                    Content = placedHere.Pad,
                    ContentTemplate = (DataTemplate)FindResource("PadGlyph"),
                    Width = 24, Height = 16,
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(isAntenna ? 24 : 5, 4, 0, 0),
                });
                cell.ToolTip = (cell.ToolTip is string t2 ? t2 + "\n" : "") + $"{placedHere.Pad.Name} is here";
            }

            // Square name in the corner (A1, B2, …) so suggestions can point at it.
            var label = CellText(SquareName(col, row), 9.5, null, bold: false);
            label.HorizontalAlignment = HorizontalAlignment.Right;
            label.VerticalAlignment = VerticalAlignment.Top;
            label.Margin = new Thickness(0, 3, 6, 0);

            if (measured is not null) label.Foreground = Brushes.White;
            else label.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            content.Children.Add(label);

            // Suggested antenna square.
            if (suggested == (col, row) && !isAntenna)
            {
                cell.BorderThickness = new Thickness(2.5);
                cell.SetResourceReference(BorderBrushProperty, "ChargingBrush");
                var hint = CellText("try antenna", 10, null, bold: true);
                hint.VerticalAlignment = VerticalAlignment.Bottom;
                hint.Margin = new Thickness(0, 0, 0, 4);
                hint.SetResourceReference(TextBlock.ForegroundProperty, measured is null ? "ChargingBrush" : "AccentTextBrush");
                if (measured is not null) hint.Foreground = Brushes.White;
                content.Children.Add(hint);
            }

            cell.Content = content;
        }
        SuggestionText.Text = suggestion;
    }

    /// <summary>
    /// Rough advice from the measured squares: where to play from, and where to try the antenna next.
    /// The antenna suggestion is the centre of the measured squares, pulled towards the weak ones
    /// (closer to where it's struggling, without abandoning the good areas).
    /// </summary>
    private ((int Col, int Row)? Square, string Text) Suggest()
    {
        var cells = Map.Cells;
        if (cells.Count == 0)
            return (null, "Measure a few squares and a suggestion shows up here.");

        var weak = cells.Where(c => LinkQuality.ScoreLevel(c.Score) > 0).OrderBy(c => c.Score).ToList();
        if (weak.Count == 0)
            return (null, "Every measured square is good, so your antenna spot works.");

        double sw = 0, sx = 0, sy = 0;
        foreach (var c in cells)
        {
            double w = 100 - c.Score + 10;
            sw += w;
            sx += w * c.Col;
            sy += w * c.Row;
        }
        var target = ((int)Math.Round(sx / sw), (int)Math.Round(sy / sw));

        if (target == (Map.AntennaCol, Map.AntennaRow))
            return (null, $"{SquareName(weak[0].Col, weak[0].Row)} is the weakest. The antenna is already central, so try raising it or clearing its view.");

        return (target, $"Move the antenna towards {SquareName(target.Item1, target.Item2)} (closer to {SquareName(weak[0].Col, weak[0].Row)}, " +
                        "the weakest square), then Start over and measure again.");
    }

    /// <summary>Inverse-distance-weighted estimate from measured squares (null when nothing is measured).</summary>
    private double? Estimate(int col, int row)
    {
        if (Map.Cells.Count == 0) return null;
        double weighted = 0, total = 0;
        foreach (var cell in Map.Cells)
        {
            double d2 = (cell.Col - col) * (cell.Col - col) + (cell.Row - row) * (cell.Row - row);
            double w = 1 / d2;
            weighted += w * cell.Score;
            total += w;
        }
        return weighted / total;
    }

    private static TextBlock CellText(string text, double size, Brush? colour, bool bold)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (colour is not null) block.Foreground = colour;
        return block;
    }
}
