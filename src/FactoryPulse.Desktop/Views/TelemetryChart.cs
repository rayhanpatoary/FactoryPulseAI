using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using FactoryPulse.Desktop.Models;

namespace FactoryPulse.Desktop.Views;

public enum ChartMetric { Temperature, Vibration, Rpm }

public sealed class TelemetryChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(nameof(Samples),
        typeof(IReadOnlyList<Reading>), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(Array.Empty<Reading>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MetricProperty = DependencyProperty.Register(nameof(Metric),
        typeof(ChartMetric), typeof(TelemetryChart),
        new FrameworkPropertyMetadata(ChartMetric.Temperature, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen Plot = Line(Color.FromRgb(120, 216, 237), 2);
    private static readonly Pen Grid = Line(Color.FromRgb(74, 96, 122), 1);
    private static readonly Brush Labels = Line(Color.FromRgb(174, 193, 214), 1).Brush;
    private static readonly Typeface Font = new("Segoe UI");

    static TelemetryChart()
    {
        LanguageProperty.OverrideMetadata(typeof(TelemetryChart), new FrameworkPropertyMetadata(
            XmlLanguage.GetLanguage("en-US"), FrameworkPropertyMetadataOptions.AffectsRender));
    }

    public IReadOnlyList<Reading> Samples { get => (IReadOnlyList<Reading>)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public ChartMetric Metric { get => (ChartMetric)GetValue(MetricProperty); set => SetValue(MetricProperty, value); }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth < 100 || ActualHeight < 40)
        {
            return;
        }

        var area = new Rect(42, 12, ActualWidth - 50, ActualHeight - 25);
        drawingContext.DrawLine(Grid, area.TopLeft, area.TopRight);
        drawingContext.DrawLine(Grid, area.BottomLeft, area.BottomRight);
        if (Samples.Count == 0)
        {
            return;
        }

        double minimum = Samples.Min(Value);
        double maximum = Samples.Max(Value);
        double span = maximum - minimum;
        var start = Samples[0].TimestampUtc;
        double seconds = Math.Max(1, (Samples[^1].TimestampUtc - start).TotalSeconds);
        var trace = new StreamGeometry();
        using (StreamGeometryContext geometry = trace.Open())
        {
            geometry.BeginFigure(Coordinates(Samples[0]), isFilled: false, isClosed: false);
            for (int index = 1; index < Samples.Count; index++)
            {
                geometry.LineTo(Coordinates(Samples[index]), isStroked: true, isSmoothJoin: true);
            }
        }

        trace.Freeze();
        drawingContext.DrawGeometry(null, Plot, trace);
        drawingContext.DrawEllipse(Plot.Brush, null, Coordinates(Samples[^1]), 3, 3);
        if (span == 0)
        {
            WriteTick(maximum, area.Top + area.Height / 2 - 7);
        }
        else
        {
            WriteTick(maximum, area.Top - 7);
            WriteTick(minimum, area.Bottom - 7);
        }

        Point Coordinates(Reading reading) => new(
            area.Left + (reading.TimestampUtc - start).TotalSeconds * area.Width / seconds,
            area.Bottom - area.Height * (span == 0 ? 0.5 : (Value(reading) - minimum) / span));

        void WriteTick(double value, double y)
        {
            CultureInfo culture = Language.GetSpecificCulture();
            string measure = value.ToString(Metric == ChartMetric.Rpm ? "0" : "0.#", culture);
            var text = new FormattedText(measure, culture, FlowDirection, Font, 11, Labels,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(text, new Point(Math.Max(0, area.Left - text.Width - 5), y));
        }
    }

    private double Value(Reading reading) => Metric switch
    {
        ChartMetric.Temperature => reading.Temperature,
        ChartMetric.Vibration => reading.Vibration,
        _ => reading.Rpm
    };

    private static Pen Line(Color color, double width)
    {
        var pen = new Pen(new SolidColorBrush(color), width);
        pen.Freeze();
        return pen;
    }
}
