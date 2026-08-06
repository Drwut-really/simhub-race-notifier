using RaceNotifier.Settings;
using Xunit;

namespace RaceNotifier.Tests
{
    public class RaceNotifierSettingsTests
    {
        private static Preset P(int actionIndex) => new Preset { ActionIndex = actionIndex };

        [Fact]
        public void CanAddPreset_IsTrueBelowTheCap()
        {
            var s = new RaceNotifierSettings();
            for (int i = 1; i < RaceNotifierSettings.MaxMessages; i++)
                s.Presets.Add(P(i));

            Assert.True(s.CanAddPreset());
        }

        [Fact]
        public void CanAddPreset_IsFalseAtTheCap()
        {
            var s = new RaceNotifierSettings();
            for (int i = 1; i <= RaceNotifierSettings.MaxMessages; i++)
                s.Presets.Add(P(i));

            Assert.False(s.CanAddPreset());
        }
    }
}
