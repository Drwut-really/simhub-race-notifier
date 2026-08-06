using RaceNotifier.Settings;
using Xunit;

namespace RaceNotifier.Tests
{
    /// <summary>
    /// These pin DEFAULTS, which matter more than they look: a Preset deserialized from a settings
    /// file written before this feature existed gets these values, so they decide whether upgrading
    /// silently changes anyone's behavior.
    /// </summary>
    public class PresetTests
    {
        [Fact]
        public void NewPreset_IsButtonOnly_SoUpgradingCannotStartSendingByItself()
        {
            Assert.Equal(TriggerKind.ButtonOnly, new Preset().Trigger);
        }

        [Fact]
        public void NewPreset_FiresInRaceOnly()
        {
            var p = new Preset();

            Assert.True(p.FireInRace);
            Assert.False(p.FireInPractice);
            Assert.False(p.FireInQualifying);
            Assert.False(p.FireInOther);
        }
    }
}
