using Xunit;

namespace G923LedPlugin.Tests
{
    public class LedLogicTests
    {
        [Theory]
        [InlineData(5000, 0, 0, 0)]
        [InlineData(6100, 0.05, 0, 1)]
        [InlineData(6500, 1, 0, 3)]
        [InlineData(6900, 1, 0.9, 5)]
        public void FollowsSimHubShiftLights(double rpm, double s1, double s2, int leds)
        {
            var t = LedLogic.Compute(rpm, 8000, 7000, s1, s2);
            Assert.False(t.AtRedline);
            Assert.Equal(leds, LedLogic.ToLevel(t.Progress, 5));
        }

        [Fact]
        public void RedlineComesFromSimHubNotFromMaxRpm()
        {
            Assert.True(LedLogic.Compute(5000, 8000, 5000, 1, 1).AtRedline);
            Assert.False(LedLogic.Compute(7900, 8000, 7950, 1, 0.9).AtRedline);
        }

        [Fact]
        public void FallsBackWithoutRedline()
        {
            Assert.Equal(0, LedLogic.Compute(5000, 8000, 0, 1, 1).Progress);
            Assert.True(LedLogic.Compute(7700, 8000, 0, 0, 0).AtRedline);
        }

        [Fact]
        public void InvalidDataTurnsLedsOff()
        {
            Assert.Equal(0, LedLogic.Compute(5000, 0, 0, 1, 1).Progress);
            Assert.Equal(0, LedLogic.Compute(double.NaN, 8000, 7000, 1, 1).Progress);
            Assert.Equal(0, LedLogic.Compute(5000, 8000, 7000, double.NaN, double.NaN).Progress);
        }

        [Fact]
        public void BlinkStartsOnAndAlternates()
        {
            Assert.True(LedLogic.BlinkOn(0, 100));
            Assert.True(LedLogic.BlinkOn(99, 100));
            Assert.False(LedLogic.BlinkOn(100, 100));
            Assert.True(LedLogic.BlinkOn(200, 100));
        }
    }
}
