using System.Linq;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using Xunit;

namespace RaceNotifier.Tests
{
    public class TriggerPlanTests
    {
        private static RaceNotifierSettings SettingsWith(params Preset[] presets)
        {
            var s = new RaceNotifierSettings { AutoMessagesEnabled = true };
            foreach (var p in presets) s.Presets.Add(p);
            return s;
        }

        private static Preset Triggered(int actionIndex, TriggerKind kind = TriggerKind.EnteringPit)
        {
            return new Preset { ActionIndex = actionIndex, Enabled = true, Trigger = kind };
        }

        [Fact]
        public void Build_IncludesAnEnabledTriggeredPreset()
        {
            var plan = TriggerPlan.Build(SettingsWith(Triggered(4)));

            Assert.Equal(4, Assert.Single(plan.Rules).ActionIndex);
        }

        [Fact]
        public void Build_SkipsButtonOnlyPresets()
        {
            var plan = TriggerPlan.Build(SettingsWith(Triggered(1, TriggerKind.ButtonOnly)));

            Assert.Empty(plan.Rules);
        }

        [Fact]
        public void Build_SkipsDisabledPresets()
        {
            var preset = Triggered(1);
            preset.Enabled = false;

            Assert.Empty(TriggerPlan.Build(SettingsWith(preset)).Rules);
        }

        [Fact]
        public void Build_SkipsUnassignedActionIndex()
        {
            // 0 means "no bindable slot"; firing it would hit a preset lookup that cannot match.
            Assert.Empty(TriggerPlan.Build(SettingsWith(Triggered(0))).Rules);
        }

        [Fact]
        public void Build_SkipsActionIndexAboveTheCap()
        {
            Assert.Empty(TriggerPlan.Build(SettingsWith(Triggered(RaceNotifierSettings.MaxMessages + 1))).Rules);
        }

        [Fact]
        public void Build_FlattensTheSessionTickboxesIntoAMask()
        {
            var preset = Triggered(1);
            preset.FireInPractice = true;
            preset.FireInQualifying = false;
            preset.FireInRace = true;
            preset.FireInOther = false;

            var rule = TriggerPlan.Build(SettingsWith(preset)).Rules.Single();

            Assert.True(rule.AllowsSession(SessionKind.Practice));
            Assert.False(rule.AllowsSession(SessionKind.Qualifying));
            Assert.True(rule.AllowsSession(SessionKind.Race));
            Assert.False(rule.AllowsSession(SessionKind.Other));
        }

        [Fact]
        public void Build_CarriesTheGlobalToggles()
        {
            var s = SettingsWith();
            s.AutoMessagesEnabled = false;
            s.AllowAutoDuringReplay = true;
            s.AllowAutoWhileSpectating = true;

            var plan = TriggerPlan.Build(s);

            Assert.False(plan.AutoMessagesEnabled);
            Assert.True(plan.AllowDuringReplay);
            Assert.True(plan.AllowWhileSpectating);
        }

        [Fact]
        public void Build_NullSettings_ReturnsAnEmptyPlan()
        {
            var plan = TriggerPlan.Build(null);

            Assert.Empty(plan.Rules);
            Assert.False(plan.AutoMessagesEnabled);
        }

        /// <summary>
        /// THE thread-safety contract. The plan is built on the WPF thread and read on SimHub's data
        /// thread; if a rule held a reference back to the live Preset, a settings edit would be seen
        /// mid-tick by the engine. Every rule must be a value-typed copy.
        /// </summary>
        [Fact]
        public void Build_EditingThePresetAfterwards_DoesNotChangeThePlan()
        {
            var preset = Triggered(1, TriggerKind.EnteringPit);
            preset.TriggerFlag = FlagKind.Yellow;
            preset.FireInRace = true;

            var plan = TriggerPlan.Build(SettingsWith(preset));

            preset.Trigger = TriggerKind.FastestLap;
            preset.TriggerFlag = FlagKind.Checkered;
            preset.ActionIndex = 9;
            preset.FireInRace = false;

            var rule = plan.Rules.Single();
            Assert.Equal(TriggerKind.EnteringPit, rule.Kind);
            Assert.Equal(FlagKind.Yellow, rule.Flag);
            Assert.Equal(1, rule.ActionIndex);
            Assert.True(rule.AllowsSession(SessionKind.Race));
        }

        // Settings are JSON on disk and hand-editable. C# does not validate enum ranges on
        // deserialization, and FlagKind/TriggerKind values are used as SHIFT COUNTS - and C# masks
        // shift counts, so (1 << 32) is (1 << 0). A corrupt TriggerFlag of 32 would therefore
        // silently fire on Green. Reject out-of-range values at Build instead.

        [Theory]
        [InlineData(32)]
        [InlineData(-1)]
        [InlineData(11)]
        [InlineData(int.MaxValue)]
        public void Build_SkipsARuleWithAnOutOfRangeFlag(int rawFlag)
        {
            var preset = Triggered(1, TriggerKind.Flag);
            preset.TriggerFlag = (FlagKind)rawFlag;

            Assert.Empty(TriggerPlan.Build(SettingsWith(preset)).Rules);
        }

        [Fact]
        public void Build_SkipsARuleWithAnOutOfRangeTriggerKind()
        {
            var preset = Triggered(1);
            preset.Trigger = (TriggerKind)99;

            Assert.Empty(TriggerPlan.Build(SettingsWith(preset)).Rules);
        }

        [Fact]
        public void Build_AcceptsAnOutOfRangeFlagWhenTheTriggerIsNotAFlagTrigger()
        {
            // The flag is irrelevant to a pit trigger, so a stale value must not disable the rule.
            var preset = Triggered(1, TriggerKind.EnteringPit);
            preset.TriggerFlag = (FlagKind)32;

            Assert.Single(TriggerPlan.Build(SettingsWith(preset)).Rules);
        }

        [Fact]
        public void Build_SkipsNullPresetsWithoutThrowing()
        {
            var s = SettingsWith(Triggered(1));
            s.Presets.Add(null);

            Assert.Single(TriggerPlan.Build(s).Rules);
        }

        [Fact]
        public void Empty_HasNoRulesAndIsOff()
        {
            Assert.Empty(TriggerPlan.Empty.Rules);
            Assert.False(TriggerPlan.Empty.AutoMessagesEnabled);
        }
    }
}
