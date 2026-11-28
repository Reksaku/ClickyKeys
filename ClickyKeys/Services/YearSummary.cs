using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ClickyKeys
{
    /// <summary>One ranked entry (key or mouse button) with its count.</summary>
    public sealed record TopEntry(string Name, long Count);

    /// <summary>
    /// "Your year with ClickyKeys": a read-only digest of the local, aggregate
    /// statistics (keystats.json + uptime.json). Built from counters only —
    /// those files deliberately hold no per-day history or timestamps beyond
    /// the first-recorded date, so the summary covers "since you started"
    /// rather than inventing a record day it can't know.
    /// </summary>
    public sealed class YearSummary
    {
        public DateTime SinceUtc { get; init; }
        public DateTime NowUtc { get; init; }

        /// <summary>Whole days between the first recorded launch and now (min 1).</summary>
        public int DaysWithApp { get; init; }

        public long KeyPresses { get; init; }
        public long MouseClicks { get; init; }
        public long WheelTicks { get; init; }
        public long GamepadPresses { get; init; }
        public long TotalInputs => KeyPresses + MouseClicks + WheelTicks + GamepadPresses;

        public TimeSpan Uptime { get; init; }

        /// <summary>Most-pressed keys, highest first (up to <see cref="TopKeyCount"/>).</summary>
        public IReadOnlyList<TopEntry> TopKeys { get; init; } = Array.Empty<TopEntry>();

        public TopEntry? TopMouseButton { get; init; }

        /// <summary>Inputs per hour of running time; null until there is enough
        /// uptime for the number to mean something.</summary>
        public double? InputsPerHour =>
            Uptime >= TimeSpan.FromMinutes(10) ? TotalInputs / Uptime.TotalHours : null;

        public const int TopKeyCount = 5;

        /// <summary>
        /// Pure builder used by the UI and by tests. <paramref name="uptimeFirstUtc"/>
        /// and the snapshot's own first-recorded date are combined: the earlier
        /// one is when the user started.
        /// </summary>
        public static YearSummary Build(KeyStatsSnapshot keys, TimeSpan uptime, DateTime? uptimeFirstUtc, DateTime nowUtc)
        {
            var candidates = new List<DateTime>();
            if (keys.FirstRecordedUtc != default) candidates.Add(keys.FirstRecordedUtc);
            if (uptimeFirstUtc is { } u && u != default) candidates.Add(u);
            var since = candidates.Count > 0 ? candidates.Min() : nowUtc;
            if (since > nowUtc) since = nowUtc;

            var topKeys = keys.Keys
                .Where(kv => kv.Value > 0)
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Take(TopKeyCount)
                .Select(kv => new TopEntry(FriendlyKeyName.ForKey(kv.Key), kv.Value))
                .ToList();

            var topMouse = keys.Mouse
                .Where(kv => kv.Value > 0)
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new TopEntry(FriendlyKeyName.ForMouseButton(kv.Key), kv.Value))
                .FirstOrDefault();

            return new YearSummary
            {
                SinceUtc = since,
                NowUtc = nowUtc,
                DaysWithApp = Math.Max(1, (int)Math.Floor((nowUtc - since).TotalDays)),
                KeyPresses = Math.Max(0, keys.TotalKeyPresses),
                MouseClicks = Math.Max(0, keys.TotalMouseClicks),
                WheelTicks = Math.Max(0, keys.TotalWheelTicks),
                GamepadPresses = Math.Max(0, keys.TotalGamepadPresses),
                Uptime = uptime < TimeSpan.Zero ? TimeSpan.Zero : uptime,
                TopKeys = topKeys,
                TopMouseButton = topMouse,
            };
        }

        /// <summary>
        /// Reads the live statistics: flushes the running collectors first so
        /// the files match memory, then parses them. Never throws; missing or
        /// unreadable files count as zero.
        /// </summary>
        public static YearSummary LoadCurrent()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClickyKeys");

            try { App.KeyStats?.Flush(); } catch (Exception ex) { Debug.WriteLine($"YearSummary key flush failed: {ex}"); }
            try { App.Uptime?.Flush(); } catch (Exception ex) { Debug.WriteLine($"YearSummary uptime flush failed: {ex}"); }

            var keys = ReadJson<KeyStatsSnapshot>(Path.Combine(dir, "keystats.json")) ?? new KeyStatsSnapshot();
            var uptimeSnap = ReadJson<UptimeSnapshot>(Path.Combine(dir, "uptime.json"));

            TimeSpan uptime = App.Uptime?.TotalUptime
                ?? TimeSpan.FromSeconds(uptimeSnap?.TotalSeconds ?? 0);

            return Build(keys, uptime, uptimeSnap?.FirstRecordedUtc, DateTime.UtcNow);
        }

        private static readonly JsonSerializerOptions ReadOpts = new() { PropertyNameCaseInsensitive = true };

        private static T? ReadJson<T>(string path) where T : class
        {
            try
            {
                return File.Exists(path)
                    ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOpts)
                    : null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"YearSummary: failed to read {path}: {ex}");
                return null;
            }
        }
    }
}
