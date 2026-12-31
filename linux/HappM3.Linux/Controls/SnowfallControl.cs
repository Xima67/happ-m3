using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace HappM3.Linux.Controls;

public sealed class SnowfallControl : Control
{
    private sealed class Flake
    {
        public double X;
        public double Y;
        public double Radius;
        public double Speed;
        public double Drift;
        public double Phase;
        public double SwaySpeed;
        public IBrush DarkCore = Brushes.White;
        public IBrush DarkGlow = Brushes.White;
        public IBrush LightCore = Brushes.White;
        public IBrush LightGlow = Brushes.White;
    }

    public static readonly StyledProperty<bool> IsDarkProperty =
        AvaloniaProperty.Register<SnowfallControl, bool>(nameof(IsDark), true);

    public bool IsDark
    {
        get => GetValue(IsDarkProperty);
        set => SetValue(IsDarkProperty, value);
    }

    private readonly List<Flake> _flakes = new();
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _timer;
    private TimeSpan _last;
    private double _time;
    private bool _attached;

    public SnowfallControl()
    {
        IsHitTestVisible = false;
        Randomize();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => OnFrame();
    }

    private void Randomize()
    {
        var random = new Random(20261231);
        const int count = 130;
        for (var i = 0; i < count; i++)
        {
            var depth = 0.25 + random.NextDouble() * 0.75;
            var alphaCore = (byte)(70 + depth * 165);
            var alphaGlow = (byte)(12 + depth * 48);
            var radius = 0.9 + depth * 2.6;
            var flake = new Flake
            {
                X = random.NextDouble(),
                Y = random.NextDouble() * 1.1 - 0.05,
                Radius = radius,
                Speed = 0.035 + depth * 0.11,
                Drift = (random.NextDouble() - 0.5) * 0.035,
                Phase = random.NextDouble() * Math.PI * 2,
                SwaySpeed = 0.5 + random.NextDouble() * 1.3,
                DarkCore = new ImmutableSolidColorBrush(Color.FromArgb(alphaCore, 255, 255, 255)),
                DarkGlow = new ImmutableSolidColorBrush(Color.FromArgb(alphaGlow, 255, 255, 255)),
                LightCore = new ImmutableSolidColorBrush(Color.FromArgb(alphaCore, 255, 255, 255)),
                LightGlow = new ImmutableSolidColorBrush(Color.FromArgb(alphaGlow, 96, 165, 250))
            };
            _flakes.Add(flake);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _clock.Restart();
        _last = TimeSpan.Zero;
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _timer.Stop();
    }

    private void OnFrame()
    {
        if (!_attached) return;
        var now = _clock.Elapsed;
        var dt = Math.Clamp((now - _last).TotalSeconds, 0.0, 0.05);
        _last = now;
        _time += dt;
        for (var i = 0; i < _flakes.Count; i++)
        {
            var f = _flakes[i];
            f.Y += f.Speed * dt;
            f.X += (f.Drift + Math.Sin(_time * f.SwaySpeed + f.Phase) * 0.012) * dt;
            if (f.Y > 1.06)
            {
                f.Y = -0.05;
                f.X = (f.X + 0.37) % 1.0;
            }
            if (f.X < -0.02) f.X += 1.04;
            else if (f.X > 1.02) f.X -= 1.04;
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (!_attached) return;
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1 || height <= 1) return;

        var dark = IsDark;
        for (var i = 0; i < _flakes.Count; i++)
        {
            var f = _flakes[i];
            var x = f.X * width;
            var y = f.Y * height;
            var r = f.Radius;
            if (dark)
            {
                context.DrawEllipse(f.DarkGlow, null, new Point(x, y), r * 1.9, r * 1.9);
                context.DrawEllipse(f.DarkCore, null, new Point(x, y), r, r);
            }
            else
            {
                context.DrawEllipse(f.LightGlow, null, new Point(x, y), r * 2.0, r * 2.0);
                context.DrawEllipse(f.LightCore, null, new Point(x, y), r * 0.9, r * 0.9);
            }
        }
    }
}
