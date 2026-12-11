using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LibLala.Audio;
using LibLala.Audio.Analysis;

namespace Lalamachine.Desktop.Views
{
    // A slider over the waveform of a track, its value the position in seconds: in bars around a line through the middle,
    // in the played brush up to the value. Until there is a waveform, and where there is none, a line with a knob at the
    // value. Over it, with a steady beat grid, a line where each bar of the music starts. Its theme is in Styles.axaml, a
    // track as large as the slider that seeks to wherever it's clicked or dragged. Left to right only, like the waveform.
    internal sealed class WaveformSlider : Slider
    {
        public static readonly StyledProperty<Waveform?> WaveformProperty = AvaloniaProperty.Register<WaveformSlider, Waveform?>(nameof(Waveform));
        public static readonly StyledProperty<IBrush?> PlayedBrushProperty = AvaloniaProperty.Register<WaveformSlider, IBrush?>(nameof(PlayedBrush));
        public static readonly StyledProperty<IBrush?> UnplayedBrushProperty = AvaloniaProperty.Register<WaveformSlider, IBrush?>(nameof(UnplayedBrush));
        public static readonly StyledProperty<BeatGrid?> BeatGridProperty = AvaloniaProperty.Register<WaveformSlider, BeatGrid?>(nameof(BeatGrid));
        public static readonly StyledProperty<IBrush?> BarLineBrushProperty = AvaloniaProperty.Register<WaveformSlider, IBrush?>(nameof(BarLineBrush));
        public static readonly StyledProperty<IBrush?> BarLineOverWaveformBrushProperty = AvaloniaProperty.Register<WaveformSlider, IBrush?>(nameof(BarLineOverWaveformBrush));

        // In device-independent pixels, each made whole pixels on the screen so that the bars are sharp at any scaling: 2
        // wide, 1 apart.
        private const double BarWidth = 2;
        private const double BarGap = 1;
        // Silence still shows where the track is. Even heights, so that bars are centered on whole pixels too.
        private const double LineHeight = 2;
        private const double KnobRadius = 6;
        // The bars of the music, as lines across the slider: 1 wide, at every bar, or at every 4th, 16th or 64th when they'd
        // be closer than this. A track of 6 minutes at 128 BPM has 192 bars, every 4th on a slider of 1200.
        private const double BarLineWidth = 1;
        private const double MinBarLineGap = 12;
        private static readonly int[] BarLineEvery = [1, 4, 16, 64];

        // Drawn again only when what they show, the size or the scaling changes, not as the value goes on.
        private StreamGeometry? _bars;
        private Size _barsSize;
        private double _barsScaling;
        private StreamGeometry? _barLines;
        private Size _barLinesSize;
        private double _barLinesScaling;

        static WaveformSlider()
        {
            AffectsRender<WaveformSlider>(ValueProperty, MinimumProperty, MaximumProperty, WaveformProperty, PlayedBrushProperty, UnplayedBrushProperty, BeatGridProperty, BarLineBrushProperty, BarLineOverWaveformBrushProperty);
        }

        public Waveform? Waveform
        {
            get => GetValue(WaveformProperty);
            set => SetValue(WaveformProperty, value);
        }

        public IBrush? PlayedBrush
        {
            get => GetValue(PlayedBrushProperty);
            set => SetValue(PlayedBrushProperty, value);
        }

        public IBrush? UnplayedBrush
        {
            get => GetValue(UnplayedBrushProperty);
            set => SetValue(UnplayedBrushProperty, value);
        }

        // Of the track, for its bars. Null for no lines.
        public BeatGrid? BeatGrid
        {
            get => GetValue(BeatGridProperty);
            set => SetValue(BeatGridProperty, value);
        }

        public IBrush? BarLineBrush
        {
            get => GetValue(BarLineBrushProperty);
            set => SetValue(BarLineBrushProperty, value);
        }

        // Where the bar lines cross the waveform's bars: one as bright as those would hardly show on them.
        public IBrush? BarLineOverWaveformBrush
        {
            get => GetValue(BarLineOverWaveformBrushProperty);
            set => SetValue(BarLineOverWaveformBrushProperty, value);
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var size = Bounds.Size;
            if (size.Width <= 0 || size.Height <= 0)
            {
                return;
            }

            var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var bars = Bars(size, scaling);
            var range = Maximum - Minimum;
            var played = range > 0 ? Math.Clamp((Value - Minimum) / range, 0, 1) * size.Width : 0;
            using (context.PushClip(new Rect(0, 0, played, size.Height)))
            {
                context.DrawGeometry(PlayedBrush, null, bars);
            }
            using (context.PushClip(new Rect(played, 0, size.Width - played, size.Height)))
            {
                context.DrawGeometry(UnplayedBrush, null, bars);
            }
            if (BarLines(size, scaling) is { } barLines)
            {
                context.DrawGeometry(BarLineBrush, null, barLines);
                using (context.PushGeometryClip(bars))
                {
                    context.DrawGeometry(BarLineOverWaveformBrush, null, barLines);
                }
            }
            if (Waveform is null)
            {
                // All of it inside the slider, at either end too.
                var x = Math.Clamp(played, KnobRadius, Math.Max(KnobRadius, size.Width - KnobRadius));
                context.DrawEllipse(PlayedBrush, null, new Point(x, Middle(size, scaling)), KnobRadius, KnobRadius);
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == WaveformProperty || change.Property == MinimumProperty || change.Property == MaximumProperty)
            {
                _bars = null;
            }
            if (change.Property == BeatGridProperty || change.Property == WaveformProperty || change.Property == MinimumProperty || change.Property == MaximumProperty)
            {
                _barLines = null;
            }
        }

        // On a whole pixel of the screen.
        private static double Middle(Size size, double scaling) => Math.Round(size.Height * scaling / 2) / scaling;

        private StreamGeometry Bars(Size size, double scaling)
        {
            if (_bars is not null && _barsSize == size && _barsScaling == scaling)
            {
                return _bars;
            }

            // In pixels of the screen from here on, and back in device-independent ones to draw.
            var width = size.Width * scaling;
            var middle = Middle(size, scaling) * scaling;
            var lineHeight = Even(LineHeight * scaling);
            var geometry = new StreamGeometry();
            using (var figures = geometry.Open())
            {
                if (Waveform is null)
                {
                    AddRectangle(figures, new Rect(0, middle - (lineHeight / 2), width, lineHeight), scaling);
                }
                else
                {
                    var (barWidth, barStep, count) = BarPixels(width, scaling);
                    // Each as long as its step is on the slider, so that a bar shows what plays where it would seek to.
                    var levels = Waveform.Bars(count, (Maximum - Minimum) * count * barStep / width);
                    for (var b = 0; b < count; b++)
                    {
                        var height = Math.Max(lineHeight, Even(levels[b] * size.Height * scaling));
                        AddRectangle(figures, new Rect(b * barStep, middle - (height / 2), barWidth, height), scaling);
                    }
                }
            }
            _bars = geometry;
            _barsSize = size;
            _barsScaling = scaling;
            return geometry;
        }

        // Null without a grid.
        private StreamGeometry? BarLines(Size size, double scaling)
        {
            var range = Maximum - Minimum;
            if (BeatGrid is not { } grid || range <= 0)
            {
                return null;
            }
            if (_barLines is not null && _barLinesSize == size && _barLinesScaling == scaling)
            {
                return _barLines;
            }

            // In pixels of the screen, like the waveform's bars.
            var pixelsPerSecond = size.Width * scaling / range;
            var lineWidth = Math.Max(1, Math.Round(BarLineWidth * scaling, MidpointRounding.AwayFromZero));
            var every = BarLineEvery.FirstOrDefault(bars => bars * grid.BarSeconds * pixelsPerSecond >= MinBarLineGap * scaling, BarLineEvery[^1]);
            var (barWidth, barStep, count) = BarPixels(size.Width * scaling, scaling);
            var geometry = new StreamGeometry();
            using (var figures = geometry.Open())
            {
                foreach (var seconds in grid.Bars(Maximum, every).Where(seconds => seconds >= Minimum))
                {
                    var x = (seconds - Minimum) * pixelsPerSecond;
                    // Through the middle of the waveform's bar there, not the gap beside it, so that each line crosses the
                    // waveform alike: a bar and a half off at most, a fraction of a beat at this scale. One of the bars drawn,
                    // not past the last. Where the line can't be in the middle, always on the same side of it.
                    if (Waveform is not null && count > 0)
                    {
                        x = (Math.Clamp(Math.Round((x - (barWidth / 2)) / barStep), 0, count - 1) * barStep) + (barWidth / 2);
                    }
                    AddRectangle(figures, new Rect(Math.Round(x - (lineWidth / 2), MidpointRounding.AwayFromZero), 0, lineWidth, size.Height * scaling), scaling);
                }
            }
            _barLines = geometry;
            _barLinesSize = size;
            _barLinesScaling = scaling;
            return geometry;
        }

        // How wide the waveform's bars are, how far apart they start and how many there are, in pixels of the screen on a
        // slider as wide. As many as fit, the gap after the last one may be off the edge.
        private static (double Width, double Step, int Count) BarPixels(double sliderWidth, double scaling)
        {
            var width = Math.Max(1, Math.Round(BarWidth * scaling, MidpointRounding.AwayFromZero));
            var step = width + Math.Max(1, Math.Round(BarGap * scaling, MidpointRounding.AwayFromZero));
            return (width, step, Math.Max(0, (int)Math.Floor((sliderWidth - width) / step) + 1));
        }

        private static double Even(double pixels) => 2 * Math.Round(pixels / 2, MidpointRounding.AwayFromZero);

        private static void AddRectangle(StreamGeometryContext figures, Rect pixels, double scaling)
        {
            var rectangle = pixels * (1 / scaling);
            figures.BeginFigure(rectangle.TopLeft, isFilled: true);
            figures.LineTo(rectangle.TopRight);
            figures.LineTo(rectangle.BottomRight);
            figures.LineTo(rectangle.BottomLeft);
            figures.EndFigure(isClosed: true);
        }
    }
}
