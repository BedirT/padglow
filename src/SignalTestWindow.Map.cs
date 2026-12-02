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
                MapGrid.Children.Add(cell);
            }
        if (Map.AntennaCol < 0) _placing = Antenna;
        RenderChips();
        RenderMap();
    }

    internal void ShowMapTab() => Tab_Click(MapTab, new RoutedEventArgs());

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        bool map = ReferenceEquals(sender, MapTab);
        MapTab.IsChecked = map;
        SpotsTab.IsChecked = !map;
        MapPanel.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        SpotsPanel.Visibility = map ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SaveMap()
    {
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
        var antenna = Chip(Antenna, null, "Antenna", "");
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
        if (_mapSamples is not null || _placing is null) return;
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

    private void Measure_Click(object sender, RoutedEventArgs e)
    {
        var placed = _placed.Keys.Where(id => _pads.Any(p => p.Id == id && p.State.Connected)).ToList();
        if (placed.Count == 0)
        {
            MapStatus.Text = "Place at least one switched-on controller on the map first.";
            return;
        }
        _mapSamples = placed.ToDictionary(id => id, _ => new List<LinkQuality?>());
        _mapStartUtc = DateTime.UtcNow;
        MeasureButton.IsEnabled = false;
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
        _placed.Clear();
        _placing = _pads.FirstOrDefault(p => p.State.Connected)?.Id;
        MapProgressFill.Width = 0;
        MeasureButton.IsEnabled = true;
        MapStatus.Text = $"Measured {measured} square{(measured == 1 ? "" : "s")}. Move the controllers to new squares, place them again and measure.";
        RenderChips(force: true);
        RenderMap();
    }

    private void NewMap_Click(object sender, RoutedEventArgs e)
    {
        if (Map.Cells.Count > 0 &&
            MessageBox.Show(this, "Start a new map? Measured squares will be cleared (the antenna stays).", "Padglow",
                MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        Map.Cells.Clear();
        _placed.Clear();
        SaveMap();
        RenderChips(force: true);
        RenderMap();
        MapStatus.Text = "New map. Place the controllers and measure.";
    }

    // ---- Drawing -------------------------------------------------------------------------

    private void RenderMap()
    {
        var good = (SolidColorBrush)FindResource("FullBrush");
        var okay = (SolidColorBrush)FindResource("ChargingBrush");
        var poor = (SolidColorBrush)FindResource("LowBrush");
        Color LevelColour(double score) => LinkQuality.ScoreLevel(score) switch { 0 => good.Color, 1 => okay.Color, _ => poor.Color };

        foreach (Button cell in MapGrid.Children)
        {
            var (col, row) = ((int, int))cell.Tag;
            var measured = Map.Cells.FirstOrDefault(c => c.Col == col && c.Row == row);
            bool isAntenna = Map.AntennaCol == col && Map.AntennaRow == row;
            var placedHere = _placed.Where(p => p.Value == (col, row))
                .Select(p => _pads.FirstOrDefault(x => x.Id == p.Key)).OfType<SignalPadViewModel>().FirstOrDefault();

            var content = new Grid();
            cell.BorderThickness = new Thickness(0);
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
                var text = CellText("~" + estimate.ToString("0"), 13, null, bold: false);
                text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                content.Children.Add(text);
                cell.ToolTip = $"Estimated from nearby measurements: ~{estimate:0}";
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
                    Width = 28, Height = 19,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 4, 4),
                });
                cell.ToolTip = (cell.ToolTip is string t2 ? t2 + "\n" : "") + $"{placedHere.Pad.Name} is here";
            }

            cell.Content = content;
        }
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
