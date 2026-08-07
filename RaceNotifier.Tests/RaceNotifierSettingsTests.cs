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

        [Fact]
        public void EnsureInitialized_AssignsAnIndexToAnUnassignedPreset()
        {
            var s = new RaceNotifierSettings();
            s.Presets.Add(P(0));

            s.EnsureInitialized();

            Assert.Equal(1, s.Presets[0].ActionIndex);
        }

        [Fact]
        public void EnsureInitialized_ResolvesDuplicateIndexes()
        {
            var s = new RaceNotifierSettings();
            s.Presets.Add(P(3));
            s.Presets.Add(P(3));

            s.EnsureInitialized();

            Assert.Equal(3, s.Presets[0].ActionIndex);
            Assert.Equal(1, s.Presets[1].ActionIndex);
        }

        [Fact]
        public void EnsureInitialized_ReassignsAnIndexAboveTheCap()
        {
            var s = new RaceNotifierSettings();
            s.Presets.Add(P(RaceNotifierSettings.MaxMessages + 1));

            s.EnsureInitialized();

            Assert.Equal(1, s.Presets[0].ActionIndex);
        }

        /// <summary>
        /// EnsureInitialized used to drop nulls with an in-place RemoveAll. It runs on the WPF
        /// thread (the settings panel calls it when it opens), while the dispatcher may be
        /// enumerating the very same list on SimHub's data thread for an automatic send — which
        /// throws "Collection was modified" in the worst possible place. Replacing the list instead
        /// means an enumeration already in flight finishes safely against the old one.
        /// </summary>
        [Fact]
        public void EnsureInitialized_ReplacesTheListInsteadOfMutatingItInPlace()
        {
            var s = new RaceNotifierSettings();
            s.Presets.Add(P(1));
            s.Presets.Add(null);
            var originalList = s.Presets;
            int originalCount = originalList.Count;

            s.EnsureInitialized();

            Assert.NotSame(originalList, s.Presets);
            Assert.Equal(originalCount, originalList.Count); // the old list is untouched
            Assert.Single(s.Presets);
        }

        [Fact]
        public void EnsureInitialized_ReplacesTheDestinationListToo()
        {
            var s = new RaceNotifierSettings();
            s.Destinations.Add(new Destination());
            s.Destinations.Add(null);
            var originalList = s.Destinations;

            s.EnsureInitialized();

            Assert.NotSame(originalList, s.Destinations);
            Assert.Equal(2, originalList.Count);
            Assert.Single(s.Destinations);
        }

        [Fact]
        public void NextFreeActionIndex_ReusesGaps()
        {
            var s = new RaceNotifierSettings();
            s.Presets.Add(P(1));
            s.Presets.Add(P(3));

            Assert.Equal(2, s.NextFreeActionIndex());
        }

        [Fact]
        public void NextFreeActionIndex_ReturnsZeroWhenEverySlotIsTaken()
        {
            var s = new RaceNotifierSettings();
            for (int i = 1; i <= RaceNotifierSettings.MaxMessages; i++)
                s.Presets.Add(P(i));

            Assert.Equal(0, s.NextFreeActionIndex());
        }
    }
}
