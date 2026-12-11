using LibLala.Audio;
using NUnit.Framework;

namespace LibLala.Unittests.Audio
{
    public sealed class BeatGridTest
    {
        // 120 BPM, a bar every 2 s from the second beat.
        private static BeatGrid Grid(double musicStart) => new(120, 0.1, 1, 256, 0.6, musicStart, 100);

        [Test]
        public void TheBars_StartOnTheDownbeats()
        {
            Assert.That(Grid(musicStart: 0.6).Bars(until: 9, every: 1), Is.EqualTo(new[] { 0.6, 2.6, 4.6, 6.6, 8.6 }).Within(1e-9));
        }

        // Like the phrases: 8.6 s is the fifth bar, 10.6 s the sixth.
        [TestCase(8.6, new[] { 0.6, 8.6, 16.6 })]
        [TestCase(10.6, new[] { 2.6, 10.6, 18.6 })]
        public void EveryFewBars_AreCountedFromTheOneTheMusicStartsIn(double musicStart, double[] bars)
        {
            Assert.That(Grid(musicStart).Bars(until: 20, every: 4), Is.EqualTo(bars).Within(1e-9));
        }

        // The intro's bars from 0.3 s, the rest's from 0.45 s. The music starts at 32.45 s, the intro ends half a beat
        // before: not at 32.3 s.
        [TestCase(40, new[] { 0.3, 8.3, 16.3, 24.3, 32.45 })]
        [TestCase(20, new[] { 0.3, 8.3, 16.3 })]
        public void AnIntroWithAGridOfItsOwn_HasItsBarsUntilItEnds(double until, double[] bars)
        {
            var grid = new BeatGrid(120, 0.45, 1, 300, 0.45, 32.45, 200) { Intro = new BeatGrid(120, 0.3, 1, 64, 0.3, 0.3, 30) };

            Assert.That(grid.Bars(until, every: 4), Is.EqualTo(bars).Within(1e-9));
        }
    }
}
