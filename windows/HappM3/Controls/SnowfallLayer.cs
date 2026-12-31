using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace HappM3.Controls;

public sealed class SnowfallLayer : FrameworkElement
{
    private sealed class Flake
    {
        public double X;
        public double StartY;
        public double Radius;
        public double Speed;
        public double Sway;
        public double Phase;
        public double Drift;
        public double Opacity;
        public Brush MainBrush = Brushes.White;
        public Brush? CoreBrush;
    }

    private readonly List<Flake> _flakes = new();
    private readonly Stopwatch _clock = new();
    private bool _attached;
    private bool? _darkMode;
    private double _time;

    public SnowfallLayer()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    private void Attach()
    {
        if (_attached) return;
        _attached = true;
        EnsureFlakes();
        _clock.Restart();
        _time = 0;
        CompositionTarget.Rendering += OnRendering;
    }

    private void Detach()
    {
        if (!_attached) return;
        _attached = false;
        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        _time = _clock.Elapsed.TotalSeconds;
        InvalidateVisual();
    }

    private void EnsureFlakes()
    {
        if (_flakes.Count > 0) return;
        var random = new Random(20261231);
        for (var i = 0; i < 130; i++)
        {
            var depth = random.NextDouble();
            _flakes.Add(new Flake
            {
                X = random.NextDouble(),
                StartY = random.NextDouble(),
                Radius = 1.0 + depth * 3.2,
                Speed = 0.025 + depth * 0.055,
                Sway = 0.6 + random.NextDouble() * 1.4,
                Phase = random.NextDouble() * Math.PI * 2.0,
                Drift = (random.NextDouble() - 0.5) * 28.0,
                Opacity = 0.35 + depth * 0.5
            });
        }
    }

    private void UpdateTheme()
    {
        var background = TryFindResource("Background") as SolidColorBrush;
        var dark = background == null || Luminance(background.Color) < 0.5;
        if (_darkMode == dark) return;
        _darkMode = dark;
        foreach (var flake in _flakes)
        {
            var color = dark ? Color.FromRgb(255, 255, 255) : Color.FromRgb(95, 143, 191);
            var main = new SolidColorBrush(color) { Opacity = flake.Opacity * (dark ? 1.0 : 0.8) };
            main.Freeze();
            flake.MainBrush = main;
            if (dark)
            {
                flake.CoreBrush = null;
            }
            else
            {
                var core = new SolidColorBrush(Color.FromRgb(255, 255, 255)) { Opacity = flake.Opacity * 0.9 };
                core.Freeze();
                flake.CoreBrush = core;
            }
        }
    }

    private static double Luminance(Color color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        EnsureFlakes();
        UpdateTheme();

        const double margin = 24.0;
        var span = height + margin * 2.0;
        var t = _time;
        foreach (var flake in _flakes)
        {
            var y = (flake.StartY * span + flake.Speed * height * t) % span;
            if (y < 0) y += span;
            y -= margin;

            var sway = Math.Sin(t * flake.Sway + flake.Phase) * 26.0;
            var x = (flake.X * width + sway + flake.Drift * t) % width;
            if (x < 0) x += width;

            dc.DrawEllipse(flake.MainBrush, null, new Point(x, y), flake.Radius, flake.Radius);
            if (flake.CoreBrush != null)
                dc.DrawEllipse(flake.CoreBrush, null, new Point(x, y), flake.Radius * 0.55, flake.Radius * 0.55);
        }
    }
}
