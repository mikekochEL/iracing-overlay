using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RaceOverlay;

internal sealed class PanelView(PanelSettings panel) : FrameworkElement
{
    private static readonly Brush Primary = Brush("#F0F5F8");
    private static readonly Brush Muted = Brush("#A4B4C3");
    private static readonly Brush Shade = Brush("#192734");
    private static readonly Brush Highlight = Brush("#223C3A");
    private static readonly Brush Dim = Brush("#111C25");
    private static readonly Brush Positive = Brush("#F3A999");
    private TimingFrame? frame;
    private bool editing;

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public void Update(TimingFrame? next, bool layout)
    {
        frame = next;
        editing = layout;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 80 || h < 50) return;
        var area = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(area, 12, 12));
        var accent = Brush(panel.Accent switch { "Amber" => "#FAC86E", "Blue" => "#91BBFF", "Rose" => "#FF9FBD", _ => "#87E9CE" });
        var background = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Clamp(panel.Opacity, .15, 1)), 12, 21, 31));
        dc.DrawRoundedRectangle(background, editing ? new Pen(accent, 2) : null, area, 12, 12);
        double y = editing ? 34 : 9;
        if (panel.Header)
        {
            var title = panel.Widget == Widget.Pace ? $"Lap pace · last {panel.Lookback} laps" : panel.Title;
            Write(dc, title, 12, y, w - 24, panel.FontSize + 2, accent, true);
            y += panel.FontSize + 11;
        }

        if (frame is null || frame.Cars.Length == 0)
        {
            Write(dc, "Waiting for an iRacing session", 12, y, w - 24, panel.FontSize, Muted);
        }
        else
        {
            switch (panel.Widget)
            {
                case Widget.Relative: Relative(dc, frame, y, accent); break;
                case Widget.Pace: Pace(dc, frame, y, accent); break;
                default: HeadToHead(dc, frame, y, accent); break;
            }
        }
        dc.Pop();
    }

    private void Relative(DrawingContext dc, TimingFrame data, double y, Brush accent)
    {
        var fields = panel.Fields.Where(panel.AvailableFields.Contains).ToArray();
        var rowHeight = panel.FontSize + 12.0;
        var limit = Math.Max(0, Math.Min(panel.Rows, (int)((ActualHeight - y - 28) / rowHeight)));
        var own = data.Own;
        if (limit == 0 || own is null) return;

        var opponents = data.Cars.Where(car => car.Index != data.Player).Select(car => (Car: car, Gap: data.Gap(car)))
            .Where(row => row.Gap.HasValue).ToArray();
        var ahead = opponents.Where(row => row.Gap >= 0).OrderBy(row => row.Gap).ToArray();
        var behind = opponents.Where(row => row.Gap < 0).OrderByDescending(row => row.Gap).ToArray();
        var aheadLimit = Math.Min(ahead.Length, Math.Max(limit / 2, limit - 1 - behind.Length));
        var rows = ahead.Take(aheadLimit).Reverse().Append((own, (double?)0))
            .Concat(behind.Take(limit - aheadLimit - 1));
        var widths = fields.Select(field => field == "Driver" ? 2.5 : field is "Gap" or "Last lap" or "Best lap" ? 1.35 : field == "Class" ? 1.65 : 1).ToArray();
        var ratio = (ActualWidth - 24) / Math.Max(1d, widths.Sum());
        DrawTableRow(dc, fields, widths, ratio, y, 10, Muted);
        y += 19;
        int rowIndex = 0;
        foreach (var (car, gap) in rows)
        {
            var isOwn = car.Index == data.Player;
            dc.DrawRoundedRectangle(isOwn ? Highlight : rowIndex++ % 2 == 0 ? Shade : Dim, null,
                new Rect(6, y, ActualWidth - 12, rowHeight - 2), 4, 4);
            var values = fields.Select(field => field switch
            {
                "Position" => car.Position > 0 ? car.Position.ToString() : "—",
                "Number" => $"#{car.Number}",
                "Driver" => DisplayName(car),
                "Gap" => GapText(gap),
                "Last lap" => LapText(car.Last),
                "Best lap" => LapText(car.Best),
                "Lap" => car.Lap >= 0 ? car.Lap.ToString() : "—",
                "iRating" => car.Rating > 0 ? car.Rating.ToString() : "—",
                "License" => car.License,
                "Class" => car.Class,
                "Pit" => car.Pit ? "PIT" : "",
                "Incidents" => isOwn && data.Incidents >= 0 ? $"{data.Incidents}x" : "—",
                _ => ""
            }).ToArray();
            DrawTableRow(dc, values, widths, ratio, y + 4, panel.FontSize, isOwn ? accent : Primary);
            y += rowHeight;
        }
        var remaining = data.TimeLeft is > 0 and < 86400 ? $"  ·  {TimeSpan.FromSeconds(data.TimeLeft):mm\\:ss} left" : "";
        Write(dc, $"{data.Track}  ·  {data.Session}{remaining}", 12, ActualHeight - 18, ActualWidth - 24, 10, Muted);
    }

    private void Pace(DrawingContext dc, TimingFrame data, double y, Brush accent)
    {
        var ranked = data.Cars.Where(car => car.History.Length > 0)
            .Select(car => (Car: car, Avg: car.History.TakeLast(panel.Lookback).Average()))
            .OrderBy(row => row.Avg).ToArray();
        if (ranked.Length == 0)
        {
            Write(dc, "Waiting for timed laps", 12, y, ActualWidth - 24, panel.FontSize, Muted);
            return;
        }

        var line = panel.FontSize + 13.0;
        var capacity = Math.Max(0, Math.Min(panel.Rows, (int)((ActualHeight - y - 20) / line)));
        var view = ranked.Take(capacity).ToArray();
        if (view.Length > 0 && view.All(row => row.Car.Index != data.Player) &&
            Array.FindIndex(ranked, row => row.Car.Index == data.Player) is var index && index >= 0)
            view[^1] = ranked[index];

        var fastest = ranked[0].Avg;
        var scale = Math.Max(.25, view.Length == 0 ? 0 : view.Max(row => row.Avg - fastest));
        foreach (var row in view)
        {
            var (car, avg) = row;
            var delta = avg - fastest;
            var prefix = string.Join("  ", panel.Fields.Select(field => field switch
            {
                "Position" when car.Position > 0 => $"P{car.Position}",
                "Number" => $"#{car.Number}",
                "Driver" => DisplayName(car),
                _ => ""
            }).Where(value => value.Length > 0));
            var metrics = string.Join("  ", panel.Fields.Select(field => field switch
            {
                "Average" => LapText(avg),
                "Delta" => "+" + delta.ToString($"F{panel.Precision}"),
                "Samples" => $"{Math.Min(panel.Lookback, car.History.Length)}/{panel.Lookback}",
                _ => ""
            }).Where(value => value.Length > 0));
            var width = ActualWidth - 24;
            var prefixWidth = metrics.Length == 0 ? width : width * .47;
            var ink = car.Index == data.Player ? accent : Primary;
            Write(dc, prefix, 12, y, prefixWidth, panel.FontSize, ink, car.Index == data.Player);
            Write(dc, metrics, 12 + (prefix.Length == 0 ? 0 : prefixWidth), y,
                prefix.Length == 0 ? width : width - prefixWidth, panel.FontSize, ink, right: true);
            dc.DrawRoundedRectangle(Shade, null, new Rect(12, y + panel.FontSize + 4, width, 3), 1, 1);
            dc.DrawRoundedRectangle(car.Index == data.Player ? accent : Muted, null,
                new Rect(12, y + panel.FontSize + 4, Math.Max(3, width * delta / scale), 3), 1, 1);
            y += line;
        }
        Write(dc, $"{ranked.Length} with recorded pace", 12, ActualHeight - 17, ActualWidth - 24, 10, Muted);
    }

    private void HeadToHead(DrawingContext dc, TimingFrame data, double y, Brush accent)
    {
        var own = data.Own;
        if (own is null) return;
        var opponents = data.Cars.Where(car => car.Index != own.Index && !car.Pit).Select(car => (Car: car, Gap: data.Gap(car))).ToArray();
        var ahead = opponents.Where(row => row.Gap >= 0).OrderBy(row => row.Gap).FirstOrDefault();
        var behind = opponents.Where(row => row.Gap < 0).OrderByDescending(row => row.Gap).FirstOrDefault();

        DrawOpponent(ahead.Car, ahead.Gap, "Ahead");
        DrawOpponent(behind.Car, behind.Gap, "Behind");

        void DrawOpponent(CarTiming? car, double? gap, string label)
        {
            Write(dc, label.ToUpperInvariant(), 12, y, 58, 10, accent, true);
            var width = ActualWidth - 24;
            if (car is null)
            {
                Write(dc, "No tracked car", 70, y, width - 58, panel.FontSize, Muted);
                y += panel.FontSize + 15;
                return;
            }

            var row = string.Join("  ", panel.Fields.Select(field => field switch
            {
                "Number" => $"#{car.Number}",
                "Driver" => DisplayName(car),
                "Gap" => GapText(gap),
                "Last lap" => LapText(car.Last),
                _ => ""
            }).Where(value => value.Length > 0));
            Write(dc, row, 70, y, width - 58, panel.FontSize, Primary, true);
            y += panel.FontSize + 9;
            if (panel.Fields.Contains("Sectors"))
            {
                var segmentWidth = width / own.Sectors.Length;
                for (var i = 0; i < own.Sectors.Length; i++)
                {
                    var gain = car.Sectors[i] - own.Sectors[i];
                    var text = gain.HasValue ? $"S{i + 1}  {GapText(gain)}" : $"S{i + 1}  —";
                    var x = 12 + i * segmentWidth;
                    dc.DrawRoundedRectangle(Shade, null, new Rect(x, y, Math.Max(0, segmentWidth - 4), panel.FontSize + 8), 4, 4);
                    Write(dc, text, x + 5, y + 3, segmentWidth - 12, panel.FontSize - 1,
                        gain is null ? Muted : gain >= 0 ? accent : Positive);
                }
                y += panel.FontSize + 17;
            }
            else y += 8;
        }
    }

    private void DrawTableRow(DrawingContext dc, string[] values, double[] widths, double ratio, double y, int size, Brush color)
    {
        double x = 12;
        for (var i = 0; i < values.Length; i++)
        {
            var width = ratio * widths[i];
            Write(dc, values[i], x, y, width - 5, size, color);
            x += width;
        }
    }

    private string LapText(double time) => time > 0 ? time.ToString($"F{panel.Precision}") : "—";
    private string GapText(double? gap) => gap.HasValue ? gap.Value.ToString($"+0.{new string('0', panel.Precision)};-0.{new string('0', panel.Precision)};0.{new string('0', panel.Precision)}") : "—";

    private string DisplayName(CarTiming car)
    {
        var parts = car.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return car.Name;
        return panel.NameFormat switch { "Last name" => parts[^1], "Initial + last" => $"{parts[0][0]}. {parts[^1]}", _ => car.Name };
    }

    private void Write(DrawingContext dc, string text, double x, double y, double width, int size, Brush brush, bool bold = false, bool right = false)
    {
        if (width < 3 || text.Length == 0) return;
        var layout = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = width,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = right ? TextAlignment.Right : TextAlignment.Left
        };
        dc.DrawText(layout, new Point(x, y));
    }
}
