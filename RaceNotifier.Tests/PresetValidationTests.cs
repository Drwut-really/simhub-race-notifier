using System.Collections.Generic;
using RaceNotifier.Settings;
using Xunit;

namespace RaceNotifier.Tests
{
    /// <summary>
    /// Validation is ADVISORY - it drives the warning glyph in the settings UI and never blocks a
    /// send. These pin the existing behavior so the trigger work can't quietly change it.
    /// </summary>
    public class PresetValidationTests
    {
        private static Destination Dest(string id, string url = "https://example.invalid/hook")
        {
            return new Destination { Id = id, Type = DestinationType.Discord, DiscordWebhookUrl = url };
        }

        private static Preset Ready(string destId)
        {
            return new Preset { Text = "Box this lap", TargetDestinationIds = new List<string> { destId } };
        }

        [Fact]
        public void AFullyConfiguredPreset_HasNoComplaint()
        {
            var dests = new List<Destination> { Dest("d1") };

            Assert.Null(PresetValidation.Describe(Ready("d1"), dests));
            Assert.True(PresetValidation.IsOk(Ready("d1"), dests));
        }

        [Fact]
        public void MissingText_IsReported()
        {
            var preset = Ready("d1");
            preset.Text = "";

            Assert.NotNull(PresetValidation.Describe(preset, new List<Destination> { Dest("d1") }));
        }

        [Fact]
        public void NoDestinationSelected_IsReported()
        {
            var preset = Ready("d1");
            preset.TargetDestinationIds = new List<string>();

            Assert.NotNull(PresetValidation.Describe(preset, new List<Destination> { Dest("d1") }));
        }

        [Fact]
        public void ADestinationWithNoUrl_IsReported()
        {
            var dests = new List<Destination> { Dest("d1", "") };

            Assert.NotNull(PresetValidation.Describe(Ready("d1"), dests));
        }

        [Fact]
        public void NullPreset_DoesNotThrow()
        {
            Assert.Null(PresetValidation.Describe(null, new List<Destination>()));
        }
    }
}
