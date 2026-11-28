using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClickyKeys
{
    /// <summary>
    /// A badge earned from the local statistics. Everything is computed from
    /// <see cref="YearSummary"/> on demand — nothing extra is recorded; only
    /// the ids of badges the user has already seen are kept (config
    /// <c>seen_milestones</c>) so new ones can be highlighted.
    /// </summary>
    public sealed class Milestone
    {
        public required string Id { get; init; }

        /// <summary>Short symbol drawn inside the badge (Segoe UI Symbol/Emoji).</summary>
        public required string Glyph { get; init; }

        public required string NameKey { get; init; }

        /// <summary>Description format string; {0} is the formatted target.</summary>
        public required string DescriptionKey { get; init; }

        public required Func<YearSummary, long> Value { get; init; }
        public required long Target { get; init; }

        /// <summary>How the target / progress numbers are shown.</summary>
        public Func<long, string> Format { get; init; } = Milestones.FormatCount;

        /// <summary>Not shown at all until unlocked (e.g. the first-year badge,
        /// which later users can never earn).</summary>
        public bool HiddenUntilUnlocked { get; init; }
    }

    public sealed record MilestoneStatus(Milestone Milestone, long Value)
    {
        public bool Unlocked => Value >= Milestone.Target;
        public double Progress => Milestone.Target <= 0 ? 1 : Math.Clamp((double)Value / Milestone.Target, 0, 1);
    }

    public static class Milestones
    {
        /// <summary>
        /// Anyone whose statistics start before the end of ClickyKeys' first
        /// year on the market gets the "Year one" badge. Adjust if the
        /// anniversary celebration runs longer.
        /// </summary>
        public static readonly DateTime FirstYearEndUtc = new(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        public static string FormatCount(long value) => value.ToString("N0", CultureInfo.CurrentCulture);

        private static string FormatHours(long seconds) =>
            (seconds / 3600).ToString("N0", CultureInfo.CurrentCulture);

        public static IReadOnlyList<Milestone> All { get; } =
        [
            new() { Id = "first_year", Glyph = "🎂", NameKey = "Milestone_FirstYear_Name", DescriptionKey = "Milestone_FirstYear_Desc",
                    Value = s => s.SinceUtc <= FirstYearEndUtc ? 1 : 0, Target = 1, HiddenUntilUnlocked = true },
            new() { Id = "inputs_1k", Glyph = "✦", NameKey = "Milestone_Inputs1k_Name", DescriptionKey = "Milestone_Inputs_Desc",
                    Value = s => s.TotalInputs, Target = 1_000 },
            new() { Id = "inputs_100k", Glyph = "★", NameKey = "Milestone_Inputs100k_Name", DescriptionKey = "Milestone_Inputs_Desc",
                    Value = s => s.TotalInputs, Target = 100_000 },
            new() { Id = "inputs_1m", Glyph = "♛", NameKey = "Milestone_Inputs1m_Name", DescriptionKey = "Milestone_Inputs_Desc",
                    Value = s => s.TotalInputs, Target = 1_000_000 },
            new() { Id = "inputs_10m", Glyph = "♚", NameKey = "Milestone_Inputs10m_Name", DescriptionKey = "Milestone_Inputs_Desc",
                    Value = s => s.TotalInputs, Target = 10_000_000 },
            new() { Id = "uptime_10h", Glyph = "◷", NameKey = "Milestone_Uptime10h_Name", DescriptionKey = "Milestone_Uptime_Desc",
                    Value = s => (long)s.Uptime.TotalSeconds, Target = 10 * 3600, Format = FormatHours },
            new() { Id = "uptime_100h", Glyph = "⌛", NameKey = "Milestone_Uptime100h_Name", DescriptionKey = "Milestone_Uptime_Desc",
                    Value = s => (long)s.Uptime.TotalSeconds, Target = 100 * 3600, Format = FormatHours },
            new() { Id = "wheel_10k", Glyph = "⇕", NameKey = "Milestone_Wheel10k_Name", DescriptionKey = "Milestone_Wheel_Desc",
                    Value = s => s.WheelTicks, Target = 10_000 },
            new() { Id = "gamepad_1k", Glyph = "◉", NameKey = "Milestone_Gamepad1k_Name", DescriptionKey = "Milestone_Gamepad_Desc",
                    Value = s => s.GamepadPresses, Target = 1_000 },
            new() { Id = "days_365", Glyph = "❖", NameKey = "Milestone_Days365_Name", DescriptionKey = "Milestone_Days_Desc",
                    Value = s => s.DaysWithApp, Target = 365 },
        ];

        /// <summary>Status of every badge that should be visible for this summary.</summary>
        public static IReadOnlyList<MilestoneStatus> Evaluate(YearSummary summary) =>
            All.Select(m => new MilestoneStatus(m, Math.Max(0, m.Value(summary))))
               .Where(s => s.Unlocked || !s.Milestone.HiddenUntilUnlocked)
               .ToList();

        /// <summary>Ids of unlocked badges the user hasn't seen yet.</summary>
        public static IReadOnlyList<string> NewlyUnlocked(IEnumerable<MilestoneStatus> statuses, IEnumerable<string> seenIds)
        {
            var seen = new HashSet<string>(seenIds, StringComparer.Ordinal);
            return statuses.Where(s => s.Unlocked && !seen.Contains(s.Milestone.Id))
                           .Select(s => s.Milestone.Id)
                           .ToList();
        }
    }
}
