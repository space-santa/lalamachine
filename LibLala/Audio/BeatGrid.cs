using System;
using System.Collections.Generic;

namespace LibLala.Audio
{
    // Where the beats of a track are, assuming they come at a steady tempo.
    public sealed record BeatGrid
    {
        // The most that the grid may be off the music in nine of ten stretches of 16 beats, for beats to be matched by it.
        public const double SteadyDeviationMs = 8;
        public const int SteadyBeatCount = 64;

        public BeatGrid(double beatsPerMinute, double firstBeat, double deviationMs, int beatCount, double firstDownbeat, double musicStart, double musicEnd)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(beatsPerMinute);
            BeatsPerMinute = beatsPerMinute;
            FirstBeat = firstBeat;
            DeviationMs = deviationMs;
            BeatCount = beatCount;
            FirstDownbeat = firstDownbeat;
            MusicStart = musicStart;
            MusicEnd = musicEnd;
        }

        public double BeatsPerMinute { get; }

        // In seconds, of the first beat at or after the start. The grid goes on through intros and breaks without beats.
        public double FirstBeat { get; }

        // How far off the music the grid is in nine of ten stretches of 16 beats. Small for music made to a click, large for
        // a band that speeds up and slows down.
        public double DeviationMs { get; }

        // The beats that were heard on the grid.
        public int BeatCount { get; }

        // In seconds, the first beat of the first bar: one of the first four beats.
        public double FirstDownbeat { get; }

        // In seconds, the first and the last beat of the music, where the beats are heard most of the time. An intro or
        // outro without beats is before or after.
        public double MusicStart { get; }
        public double MusicEnd { get; }

        // A grid of its own for an intro before the music, whose beats weren't heard on this grid: quieter than the rest,
        // or on a beat of their own, like one that jumps in a break. Steady, for 16 bars or more. Null without one.
        public BeatGrid? Intro { get; init; }

        public double BeatSeconds => 60 / BeatsPerMinute;
        public double BarSeconds => 4 * BeatSeconds;

        // In seconds, half a beat before the music's first: an intro's beats are looked for before it, and its grid holds
        // up to it.
        internal double IntroEnd => MusicStart - (BeatSeconds / 2);

        // The grid that the beats are on at a time in the track, in seconds: the intro's before its end.
        internal BeatGrid At(double seconds) => Intro is { } intro && seconds < IntroEnd ? intro : this;

        // The bar the music starts in, counted from the first downbeat. A music start just before a downbeat is in the bar
        // from it.
        internal int MusicStartBar => (int)Math.Max(0, Math.Floor((MusicStart + (BeatSeconds / 4) - FirstDownbeat) / BarSeconds));

        // The bar after the last beat of the music, counted the same. A last hit on the first beat of a bar ends the music
        // right there.
        internal int MusicEndBar => (int)Math.Ceiling((MusicEnd - (BeatSeconds / 4) - FirstDownbeat) / BarSeconds);

        // In seconds, the first beat of every so many bars from the start to a time, to see them along the track: counted
        // from the bar the music starts in, the bars before it too. Before the end of an intro with a grid of its own, the
        // intro's, counted from its music's start.
        public IReadOnlyList<double> Bars(double until, int every)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(every);
            if (Intro is not { } intro)
            {
                return BarsFrom(0, until, every);
            }
            var introEnd = Math.Min(until, IntroEnd);
            return [.. intro.BarsFrom(0, introEnd, every), .. BarsFrom(introEnd, until, every)];
        }

        private List<double> BarsFrom(double from, double until, int every)
        {
            var bars = new List<double>();
            // The first that the counting gets to at or after the start: one of the first that many bars.
            for (var bar = ((MusicStartBar % every) + every) % every; FirstDownbeat + (bar * BarSeconds) < until; bar += every)
            {
                var seconds = FirstDownbeat + (bar * BarSeconds);
                if (seconds >= from)
                {
                    bars.Add(seconds);
                }
            }
            return bars;
        }

        // The beats of the track can be matched to another's by this grid.
        public bool IsSteady => IsSteadyOf(DeviationMs, BeatCount);

        // The tempo to show for a track whose tags have none, as a whole number like the tags have it. 0 for none: only a
        // steady grid has a tempo to rely on. In a DJ's library a steady grid found without the tag has the tempo that Mixed
        // In Key tagged for 95% of the tracks, any grid for 72%, and a third of the classical ones.
        public uint ShownBeatsPerMinute => ShownBeatsPerMinuteOf(BeatsPerMinute, DeviationMs, BeatCount);

        // The same for a grid as it is stored.
        public static uint ShownBeatsPerMinuteOf(double beatsPerMinute, double deviationMs, int beatCount)
        {
            return beatsPerMinute > 0 && IsSteadyOf(deviationMs, beatCount) ? (uint)Math.Round(beatsPerMinute) : 0;
        }

        internal static bool IsSteadyOf(double deviationMs, int beatCount) => beatCount >= SteadyBeatCount && deviationMs <= SteadyDeviationMs;
    }
}
