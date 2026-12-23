using System.Windows;
using System.Windows.Media;
using NothingOnWindows.Core;

namespace NothingOnWindows.UI;

public sealed class AudioVisualizer : FrameworkElement
{
    private static readonly (string Name, string[] Colors)[] gradients =
    [
        ("Nothing", ["#F8F8F8", "#FF9EA6", "#ED2638"]),
        ("Aurora", ["#6766FF", "#20CDEB", "#75F5A9"]),
        ("Ember", ["#E83A50", "#FA8D32", "#FFE397"]),
        ("Violet", ["#8D5BF5", "#D969F2", "#FFB3CD"]),
        ("Ice", ["#5369B5", "#75B9FC", "#E9F7FF"]),
        ("Rainbow", ["#FF536A", "#FFD057", "#78DC8C", "#40BDF6", "#B18AFF"])
    ];

    private readonly float[] levels = new float[AudioSpectrum.BarCount];
    private readonly SolidColorBrush[] barBrushes = new SolidColorBrush[AudioSpectrum.BarCount];
    private int gradientIndex;

    public AudioVisualizer()
    {
        SetGradient(null);
    }

    internal string GradientName => gradients[gradientIndex].Name;
    internal string NextGradientName => gradients[(gradientIndex + 1) % gradients.Length].Name;
    internal Brush GradientBrush { get; private set; } = Brushes.White;

    internal void SetGradient(string? name)
    {
        gradientIndex = Math.Max(0, Array.FindIndex(gradients, gradient => gradient.Name == name));
        Color[] colors = gradients[gradientIndex].Colors.Select(value => (Color)ColorConverter.ConvertFromString(value)).ToArray();
        var gradientBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i < colors.Length; i++)
            gradientBrush.GradientStops.Add(new GradientStop(colors[i], (double)i / (colors.Length - 1)));
        gradientBrush.Freeze();
        GradientBrush = gradientBrush;

        for (int i = 0; i < barBrushes.Length; i++)
        {
            double position = (double)i / (barBrushes.Length - 1) * (colors.Length - 1);
            int stop = Math.Min((int)position, colors.Length - 2);
            double mix = position - stop;
            Color start = colors[stop], end = colors[stop + 1];
            var brush = new SolidColorBrush(Color.FromRgb(
                (byte)Math.Round(start.R + (end.R - start.R) * mix),
                (byte)Math.Round(start.G + (end.G - start.G) * mix),
                (byte)Math.Round(start.B + (end.B - start.B) * mix)));
            brush.Freeze();
            barBrushes[i] = brush;
        }
        InvalidateVisual();
    }

    internal void UpdateLevels(float[] spectrum)
    {
        bool changed = false;
        for (int i = 0; i < levels.Length; i++)
        {
            float target = Math.Clamp(spectrum[i], 0, 1);
            float current = levels[i];
            float next = current + (target - current) * (target > current ? .75f : .23f);
            if (next < .002f) next = 0;
            levels[i] = next;
            changed |= next != current;
        }
        if (changed) InvalidateVisual();
    }

    internal void Reset()
    {
        Array.Clear(levels);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        double width = RenderSize.Width, height = RenderSize.Height;
        if (width <= 0 || height <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        double step = width / levels.Length;
        double gap = Math.Max(1 / dpi.DpiScaleX, step * .3);
        double baseline = 1 / dpi.DpiScaleY;
        for (int i = 0; i < levels.Length; i++)
        {
            double left = Math.Round(i * step * dpi.DpiScaleX) / dpi.DpiScaleX;
            double right = Math.Round(((i + 1) * step - gap) * dpi.DpiScaleX) / dpi.DpiScaleX;
            double barHeight = Math.Max(baseline, Math.Round(levels[i] * height * dpi.DpiScaleY) / dpi.DpiScaleY);
            if (right > left)
                drawingContext.DrawRectangle(barBrushes[i], null, new Rect(left, height - barHeight, right - left, barHeight));
        }
    }
}
