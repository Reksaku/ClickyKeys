using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace ClickyKeys.Tests
{
    public class YearSummaryTests
    {
        private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        private static KeyStatsSnapshot Snapshot(DateTime? first = null) => new()
        {
            FirstRecordedUtc = first ?? Now.AddDays(-100),
            TotalKeyPresses = 1_200,
            TotalMouseClicks = 300,
            TotalWheelTicks = 50,
            TotalGamepadPresses = 7,
            Keys = new Dictionary<string, long>
            {
                ["W"] = 500, ["A"] = 300, ["S"] = 200, ["D"] = 150, ["Space"] = 40, ["LeftShift"] = 10, ["Q"] = 0,
            },
            Mouse = new Dictionary<string, long> { ["Left"] = 250, ["Right"] = 50 },
        };

        [Fact]
        public void SumsAllInputCategories()
        {
            var s = YearSummary.Build(Snapshot(), TimeSpan.FromHours(2), null, Now);
            Assert.Equal(1_557, s.TotalInputs);
        }

        [Fact]
        public void TopKeysAreTheFiveMostPressedWithFriendlyNames()
        {
            var s = YearSummary.Build(Snapshot(), TimeSpan.Zero, null, Now);

            Assert.Equal(YearSummary.TopKeyCount, s.TopKeys.Count);
            Assert.Equal(new long[] { 500, 300, 200, 150, 40 }, s.TopKeys.Select(k => k.Count));
            Assert.Equal("W", s.TopKeys[0].Name);
            Assert.Equal(FriendlyKeyName.ForKey("Space"), s.TopKeys[4].Name);
        }

        [Fact]
        public void TopMouseButtonIsTheMostClicked()
        {
            var s = YearSummary.Build(Snapshot(), TimeSpan.Zero, null, Now);
            Assert.Equal(250, s.TopMouseButton!.Count);
        }

        [Fact]
        public void SinceIsTheEarlierOfKeyStatsAndUptime()
        {
            var uptimeFirst = Now.AddDays(-400);
            var s = YearSummary.Build(Snapshot(Now.AddDays(-100)), TimeSpan.Zero, uptimeFirst, Now);

            Assert.Equal(uptimeFirst, s.SinceUtc);
            Assert.Equal(400, s.DaysWithApp);
        }

        [Fact]
        public void EmptyStatsGiveZerosAndAtLeastOneDay()
        {
            var s = YearSummary.Build(new KeyStatsSnapshot(), TimeSpan.Zero, null, Now);

            Assert.Equal(0, s.TotalInputs);
            Assert.Empty(s.TopKeys);
            Assert.Null(s.TopMouseButton);
            Assert.Equal(1, s.DaysWithApp);
            Assert.Null(s.InputsPerHour);
        }

        [Fact]
        public void PaceNeedsAtLeastTenMinutesOfUptime()
        {
            Assert.Null(YearSummary.Build(Snapshot(), TimeSpan.FromMinutes(9), null, Now).InputsPerHour);
            Assert.Equal(1_557 / 2.0, YearSummary.Build(Snapshot(), TimeSpan.FromHours(2), null, Now).InputsPerHour);
        }

        [Fact]
        public void FirstRecordedInTheFutureIsClampedToNow()
        {
            var s = YearSummary.Build(Snapshot(Now.AddDays(3)), TimeSpan.Zero, null, Now);
            Assert.Equal(Now, s.SinceUtc);
        }
    }

    public class MilestonesTests
    {
        private static readonly DateTime Now = new(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        private static YearSummary Summary(long keys = 0, double uptimeHours = 0, long wheel = 0, long pad = 0, DateTime? since = null) =>
            YearSummary.Build(new KeyStatsSnapshot
            {
                FirstRecordedUtc = since ?? Now.AddDays(-10),
                TotalKeyPresses = keys,
                TotalWheelTicks = wheel,
                TotalGamepadPresses = pad,
            }, TimeSpan.FromHours(uptimeHours), null, Now);

        private static MilestoneStatus Status(YearSummary s, string id) =>
            Milestones.Evaluate(s).Single(x => x.Milestone.Id == id);

        [Fact]
        public void IdsAreUnique()
        {
            var ids = Milestones.All.Select(m => m.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }

        [Fact]
        public void InputBadgesUnlockAtTheirThresholds()
        {
            Assert.False(Status(Summary(keys: 999), "inputs_1k").Unlocked);
            Assert.True(Status(Summary(keys: 1_000), "inputs_1k").Unlocked);
            Assert.False(Status(Summary(keys: 999_999), "inputs_1m").Unlocked);
            Assert.True(Status(Summary(keys: 1_000_000), "inputs_1m").Unlocked);
        }

        [Fact]
        public void ProgressIsClampedBetweenZeroAndOne()
        {
            Assert.Equal(0.5, Status(Summary(keys: 50_000), "inputs_100k").Progress);
            Assert.Equal(1.0, Status(Summary(keys: 5_000_000), "inputs_100k").Progress);
            Assert.Equal(0.0, Status(Summary(), "inputs_100k").Progress);
        }

        [Fact]
        public void UptimeWheelAndGamepadBadges()
        {
            Assert.True(Status(Summary(uptimeHours: 10), "uptime_10h").Unlocked);
            Assert.False(Status(Summary(uptimeHours: 9.9), "uptime_10h").Unlocked);
            Assert.True(Status(Summary(wheel: 10_000), "wheel_10k").Unlocked);
            Assert.True(Status(Summary(pad: 1_000), "gamepad_1k").Unlocked);
        }

        [Fact]
        public void VeteranNeedsAYearOfUse()
        {
            Assert.False(Status(Summary(since: Now.AddDays(-364)), "days_365").Unlocked);
            Assert.True(Status(Summary(since: Now.AddDays(-365)), "days_365").Unlocked);
        }

        [Fact]
        public void FirstYearBadgeIsHiddenForLaterUsers()
        {
            var early = Milestones.Evaluate(Summary(since: Milestones.FirstYearEndUtc.AddDays(-1)));
            var late = Milestones.Evaluate(Summary(since: Milestones.FirstYearEndUtc.AddDays(1)));

            Assert.True(early.Single(s => s.Milestone.Id == "first_year").Unlocked);
            Assert.DoesNotContain(late, s => s.Milestone.Id == "first_year");
        }

        [Fact]
        public void NewlyUnlockedSkipsSeenAndLockedBadges()
        {
            var statuses = Milestones.Evaluate(Summary(keys: 150_000));
            var fresh = Milestones.NewlyUnlocked(statuses, new[] { "inputs_1k" });

            Assert.Contains("inputs_100k", fresh);
            Assert.DoesNotContain("inputs_1k", fresh);
            Assert.DoesNotContain("inputs_1m", fresh);
        }
    }
}
