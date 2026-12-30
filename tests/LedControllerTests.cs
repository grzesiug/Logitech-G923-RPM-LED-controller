using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace G923LedPlugin.Tests
{
    public class LedControllerTests
    {
        private sealed class FakeWheel : IWheel
        {
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            public readonly List<(long Time, int Level)> Writes = new List<(long, int)>();
            public volatile bool Broken, Disposed;

            public string Name => "Fake";
            public int MaxLevel { get; set; } = 5;
            public int MinWriteGapMs { get; set; } = 15;
            public int MinBlinkMs { get; set; } = 50;
            public int KeepAliveMs { get; set; }

            public void SetLevel(int level)
            {
                if (Broken) throw new IOException("unplugged");
                lock (Writes) Writes.Add((_clock.ElapsedMilliseconds, level));
            }

            public List<(long Time, int Level)> Snapshot() { lock (Writes) return Writes.ToList(); }
            public void Dispose() => Disposed = true;
        }

        private sealed class Log : ILedLog
        {
            public int Warnings;
            public void Info(string m) { }
            public void Warn(string m) => Interlocked.Increment(ref Warnings);
            public void Diag(string m) { }
        }

        private static void WaitFor(Func<bool> condition, int timeoutMs = 5000)
        {
            Assert.True(SpinWait.SpinUntil(condition, timeoutMs), "Timed out");
        }

        /// <summary>Feeds telemetry at the 10 Hz of the free SimHub version.</summary>
        private static void Feed(LedController c, LedTarget t, int ms)
        {
            for (int i = 0; i < ms / 100; i++) { c.SetTarget(t); Thread.Sleep(100); }
        }

        private static readonly LedTarget Redline = new LedTarget { Progress = 1, AtRedline = true };

        [Fact]
        public void WritesOnlyOnChangeAndTurnsOffOnStop()
        {
            var wheel = new FakeWheel();
            var c = new LedController(() => wheel, new LedSettings(), new Log());
            c.Start();
            Feed(c, LedTarget.Off, 500);
            Assert.Empty(wheel.Snapshot());
            Feed(c, new LedTarget { Progress = 0.5 }, 500);
            Assert.Equal(new[] { 3 }, wheel.Snapshot().Select(w => w.Level));
            c.Stop();
            Assert.Equal(new[] { 3, 0 }, wheel.Snapshot().Select(w => w.Level));
            Assert.True(wheel.Disposed);
        }

        [Fact]
        public void BlinkStartsOnAndRespectsWheelLimits()
        {
            var wheel = new FakeWheel { MaxLevel = 10, MinWriteGapMs = 160, MinBlinkMs = 200 };
            var c = new LedController(() => wheel, new LedSettings { BlinkIntervalMs = 50 }, new Log());
            c.Start();
            WaitFor(() => c.WheelName != null);
            Thread.Sleep(200);
            Feed(c, Redline, 2000);
            c.Stop();
            var writes = wheel.Snapshot();
            Assert.Equal(10, writes[0].Level);
            Assert.InRange(writes.Count, 6, 14); // about 2 s of 200 ms phases
            // The last write may be the switch-off in Stop(), which does not wait.
            for (int i = 1; i < writes.Count - 1; i++)
            {
                Assert.NotEqual(writes[i - 1].Level, writes[i].Level);
                Assert.True(writes[i].Time - writes[i - 1].Time >= 140);
            }
        }

        [Fact]
        public void NoBlinkWhenDisabled()
        {
            var wheel = new FakeWheel();
            var c = new LedController(() => wheel, new LedSettings { BlinkAtRedline = false }, new Log());
            c.Start();
            Feed(c, Redline, 600);
            Assert.Equal(new[] { 5 }, wheel.Snapshot().Select(w => w.Level));
            c.Stop();
        }

        [Fact]
        public void TurnsOffWhenTelemetryStops()
        {
            var wheel = new FakeWheel();
            var c = new LedController(() => wheel, new LedSettings(), new Log());
            c.Start();
            c.SetTarget(new LedTarget { Progress = 1 });
            WaitFor(() => c.Level == 5);
            WaitFor(() => c.Level == 0);
            c.Stop();
        }

        [Fact]
        public void ReconnectsAfterUnplugWithoutHammering()
        {
            var wheels = new List<FakeWheel>();
            var log = new Log();
            var c = new LedController(() => { var w = new FakeWheel(); lock (wheels) wheels.Add(w); return w; }, new LedSettings(), log);
            c.Start();
            WaitFor(() => c.WheelName != null);
            wheels[0].Broken = true;
            var target = new LedTarget { Progress = 1 };
            var sw = Stopwatch.StartNew();
            WaitFor(() => { c.SetTarget(target); return wheels[0].Disposed; });
            long lost = sw.ElapsedMilliseconds;
            Assert.Null(c.WheelName);
            WaitFor(() => { c.SetTarget(target); return c.Level == 5; }, 8000);
            Assert.True(sw.ElapsedMilliseconds - lost >= 2900);
            Assert.Equal(2, wheels.Count);
            Assert.Equal(1, log.Warnings);
            c.Stop();
        }

        [Fact]
        public void MissingWheelIsLoggedOnceAndRetriedSlowly()
        {
            int attempts = 0;
            var log = new Log();
            var c = new LedController(() => { attempts++; return null; }, new LedSettings(), log);
            c.Start();
            Thread.Sleep(4000);
            c.Stop();
            Assert.Equal(2, attempts);
            Assert.Equal(1, log.Warnings);
        }

        [Fact]
        public void TestSweepsAllLedsEvenWithoutGame()
        {
            var wheel = new FakeWheel();
            var c = new LedController(() => wheel, new LedSettings { Enabled = false }, new Log());
            c.Start();
            WaitFor(() => c.WheelName != null);
            c.StartTest();
            Thread.Sleep(4000);
            var levels = wheel.Snapshot().Select(w => w.Level).ToList();
            c.Stop();
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, levels.Take(5));
            Assert.Contains(0, levels.Skip(5));
            Assert.Equal(0, levels.Last());
        }
    }
}
