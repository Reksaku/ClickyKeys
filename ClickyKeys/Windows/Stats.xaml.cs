using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace ClickyKeys
{
    /// <summary>
    /// Read-only statistics view. Mirrors the lifecycle/ownership pattern of
    /// <see cref="Info"/>: created by <see cref="MainWindow"/> with itself as
    /// the <see cref="IOverlay"/>, shown non-modally, signals back via
    /// <see cref="IOverlay.OnStatsClose"/> on close.
    ///
    /// Data source: the same JSON snapshot that <see cref="KeyStatsService"/>
    /// writes every 30 s. To avoid showing values that lag by up to half a
    /// minute, we call <see cref="KeyStatsService.Flush"/> right before
    /// reading — so the file on disk matches in-memory state at the instant
    /// the window opens.
    /// </summary>
    public partial class Stats : Window
    {
        private readonly IOverlay _mainOverlay;

        // Base (no-scrollbar) window width and whether we've widened it to make
        // room for the vertical scrollbar, so the content width stays constant.
        private double _baseWidth;
        private bool _widenedForScrollbar;

        // Path is duplicated rather than reached via a singleton accessor
        // because KeyStatsService keeps its file path private — this view is
        // intentionally a passive reader of the on-disk format. If the file
        // location ever moves, both spots need to update; the schema version
        // in the JSON guards against silent format drift.
        private static readonly string StatsFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ClickyKeys",
            "keystats.json");

        private static readonly JsonSerializerOptions JsonReadOpts = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public Stats(IOverlay mainOverlay)
        {
            _mainOverlay = mainOverlay;
            InitializeComponent();

            // Design width to widen from when the scrollbar appears.
            _baseWidth = Width;

            // Uptime sits at the top and is independent of the key-stats
            // toggle, so render it first and always.
            RenderUptime();

            // Badges also stay visible when key-stats collection is off: the
            // uptime/time-based ones still apply.
            RenderBadges();

            // Respect the "Collect key-press statistics" setting. Prefer the
            // live collector's state (the source of truth while running); fall
            // back to the persisted flag if the service isn't available. When
            // collection is off we show a notice instead of the counters and
            // skip the flush/read entirely.
            bool collecting = App.KeyStats?.IsCollecting ?? ConfigStore.Load().CollectKeyStats;
            if (!collecting)
            {
                ShowKeyStatsDisabledState();
                return;
            }

            // Force the live in-memory counters to disk so the snapshot we
            // read below isn't stale. Failure here is non-fatal — we'll just
            // show whatever the last successful save contained.
            try { App.KeyStats?.Flush(); }
            catch (Exception ex) { Debug.WriteLine($"Stats: pre-read flush failed: {ex}"); }

            LoadAndRender();
        }

        /// <summary>
        /// Fills in the uptime card. When tracking is on we flush the live
        /// service and show the current cumulative running time; when off we
        /// show a notice pointing at Settings. Prefers the live service's value
        /// (most accurate); falls back to the persisted uptime.json file when
        /// the service isn't available.
        /// </summary>
        private void RenderUptime()
        {
            bool collecting = App.Uptime?.IsCollecting ?? ConfigStore.Load().CollectUptime;
            if (!collecting)
            {
                UptimeText.Visibility = Visibility.Collapsed;
                UptimeDisabledText.Visibility = Visibility.Visible;
                return;
            }

            TimeSpan total;
            if (App.Uptime is { } svc)
            {
                try { svc.Flush(); }
                catch (Exception ex) { Debug.WriteLine($"Stats: uptime flush failed: {ex}"); }
                total = svc.TotalUptime;
            }
            else
            {
                total = TryLoadUptimeFromFile();
            }

            UptimeDisabledText.Visibility = Visibility.Collapsed;
            UptimeText.Visibility = Visibility.Visible;
            UptimeText.Text = FormatUptime(total);
        }

        /// <summary>
        /// Formats a duration as a compact "Dd Hh Mm Ss" string, dropping the
        /// larger units when they're zero (e.g. "5m 03s", "2h 00m 41s").
        /// </summary>
        private static string FormatUptime(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;

            int days = (int)t.TotalDays;
            if (days > 0)
                return $"{days}d {t.Hours}h {t.Minutes:00}m {t.Seconds:00}s";
            if (t.Hours > 0)
                return $"{t.Hours}h {t.Minutes:00}m {t.Seconds:00}s";
            if (t.Minutes > 0)
                return $"{t.Minutes}m {t.Seconds:00}s";
            return $"{t.Seconds}s";
        }

        /// <summary>
        /// Reads cumulative uptime straight from uptime.json. Only used as a
        /// fallback when the live service isn't reachable; returns zero on any
        /// failure so the card still renders.
        /// </summary>
        private static TimeSpan TryLoadUptimeFromFile()
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ClickyKeys",
                "uptime.json");

            if (!File.Exists(path))
                return TimeSpan.Zero;

            try
            {
                var json = File.ReadAllText(path);
                var snap = JsonSerializer.Deserialize<UptimeSnapshot>(json, JsonReadOpts);
                return snap == null ? TimeSpan.Zero : TimeSpan.FromSeconds(snap.TotalSeconds);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Stats: uptime file read failed: {ex}");
                return TimeSpan.Zero;
            }
        }

        /// <summary>
        /// Swaps the key-statistics portion of the window into its "collection
        /// turned off" presentation: hides the counter cards and reveals the
        /// notice that points the user at Settings. The uptime card above is
        /// unaffected. No keystats file is read in this state.
        /// </summary>
        private void ShowKeyStatsDisabledState()
        {
            DisabledPanel.Visibility = Visibility.Visible;
            TotalsPanel.Visibility = Visibility.Collapsed;
            StatsContentPanel.Visibility = Visibility.Collapsed;
            LastUpdatedText.Text = LocalizationManager.T("Stats_KeyStatsDisabled");
        }

        private void LoadAndRender()
        {
            var snapshot = TryLoadSnapshot();

            // Totals card: mouse / keys / wheel separately, plus a combined
            // line. Numbers are thousand-grouped using the OS locale so big
            // counts (gamers will hit 6-digit territory fast) stay readable.
            TotalMouseClicksText.Text = FormatCount(snapshot.TotalMouseClicks);
            TotalKeyPressesText.Text = FormatCount(snapshot.TotalKeyPresses);
            TotalWheelTicksText.Text = FormatCount(snapshot.TotalWheelTicks);
            TotalGamepadPressesText.Text = FormatCount(snapshot.TotalGamepadPresses);
            TotalCombinedText.Text = FormatCount(
                snapshot.TotalMouseClicks
                + snapshot.TotalKeyPresses
                + snapshot.TotalWheelTicks
                + snapshot.TotalGamepadPresses);

            // Per-bucket lists, sorted descending by count so the most-used
            // entries surface at the top — that's the usual reason someone
            // opens this view.
            //
            // The raw snapshot keys are System.Windows.Input enum names
            // ("OemComma", "D5", "LeftCtrl", "MouseWheelDown", ...) — fine
            // for the on-disk schema but unfriendly in the UI. We translate
            // them through FriendlyKeyName before building each StatRow so
            // the user sees the actual symbol or a spaced-out compound name
            // (",", "5", "Left Ctrl", "Wheel Down", ...).
            var keyRows = snapshot.Keys
                .Select(kv => new StatRow(FriendlyKeyName.ForKey(kv.Key), kv.Value))
                .OrderByDescending(r => r.Count)
                .ThenBy(r => r.Name, StringComparer.Ordinal)
                .ToList();

            var mouseRows = snapshot.Mouse
                .Select(kv => new StatRow(FriendlyKeyName.ForMouseButton(kv.Key), kv.Value))
                .OrderByDescending(r => r.Count)
                .ThenBy(r => r.Name, StringComparer.Ordinal)
                .ToList();

            var wheelRows = snapshot.Wheel
                .Select(kv => new StatRow(FriendlyKeyName.ForWheel(kv.Key), kv.Value))
                .OrderByDescending(r => r.Count)
                .ThenBy(r => r.Name, StringComparer.Ordinal)
                .ToList();

            // Gamepad keys are already friendly button names, so no translation
            // step — use the key directly.
            var gamepadRows = snapshot.Gamepad
                .Select(kv => new StatRow(kv.Key, kv.Value))
                .OrderByDescending(r => r.Count)
                .ThenBy(r => r.Name, StringComparer.Ordinal)
                .ToList();

            KeysList.ItemsSource = keyRows;
            MouseList.ItemsSource = mouseRows;
            WheelList.ItemsSource = wheelRows;
            GamepadList.ItemsSource = gamepadRows;

            // Empty-state placeholders — friendlier than blank cards on a
            // first run before any input has been recorded.
            KeysEmptyText.Visibility = keyRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MouseEmptyText.Visibility = mouseRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            WheelEmptyText.Visibility = wheelRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            GamepadEmptyText.Visibility = gamepadRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            LastUpdatedText.Text = snapshot.LastUpdatedUtc == default
                ? LocalizationManager.T("Stats_NoData")
                : LocalizationManager.Format("Stats_LastUpdated", snapshot.LastUpdatedUtc.ToLocalTime().ToString("g"));
        }

        private static KeyStatsSnapshot TryLoadSnapshot()
        {
            // Returning an empty snapshot on any failure (missing file, bad
            // JSON, IO error) keeps the UI rendering predictable — the user
            // sees zeros and the "no data" placeholders rather than a crash
            // dialog or a half-rendered window.
            if (!File.Exists(StatsFilePath))
                return new KeyStatsSnapshot();

            try
            {
                var json = File.ReadAllText(StatsFilePath);
                return JsonSerializer.Deserialize<KeyStatsSnapshot>(json, JsonReadOpts)
                       ?? new KeyStatsSnapshot();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Stats: failed to load {StatsFilePath}: {ex}");
                return new KeyStatsSnapshot();
            }
        }

        private static string FormatCount(long value) =>
            value.ToString("N0", CultureInfo.CurrentCulture);

        // When the vertical scrollbar's visibility flips, grow/shrink the
        // window by the scrollbar width so the card area width is unchanged.
        private void ContentScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            bool visible =
                ContentScroller.ComputedVerticalScrollBarVisibility == Visibility.Visible;

            if (visible == _widenedForScrollbar)
                return;

            double scrollbarWidth = SystemParameters.VerticalScrollBarWidth;
            Width = visible ? _baseWidth + scrollbarWidth : _baseWidth;
            _widenedForScrollbar = visible;
        }

        /// <summary>
        /// Milestone badges: unlocked ones in colour, the rest with progress.
        /// Badges unlocked since the last visit get a "new" marker, and are
        /// then remembered as seen (config seen_milestones). The card is
        /// collapsed unless one of the badges is new.
        /// </summary>
        private void RenderBadges()
        {
            var summary = YearSummary.LoadCurrent();
            var statuses = Milestones.Evaluate(summary);
            var config = ConfigStore.Load();
            var fresh = new HashSet<string>(Milestones.NewlyUnlocked(statuses, config.SeenMilestones));

            int unlocked = statuses.Count(s => s.Unlocked);
            BadgesHeaderText.Text = LocalizationManager.Format("Stats_Badges", unlocked, statuses.Count);

            var accent = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(0xE0, 0xA4, 0x1B));
            var text = (System.Windows.Media.Brush)FindResource("MaterialDesignBody");

            BadgesPanel.Children.Clear();
            foreach (var status in statuses.OrderByDescending(s => s.Unlocked).ThenByDescending(s => s.Progress))
            {
                BadgesPanel.Children.Add(MilestoneBadge.Create(
                    status, accent, System.Windows.Media.Brushes.White, text,
                    compact: false, isNew: fresh.Contains(status.Milestone.Id)));
            }

            // Collapsed by default; opened when there is something new to see.
            BadgesExpander.IsExpanded = fresh.Count > 0;

            if (fresh.Count > 0)
                ConfigStore.Update(c => c.SeenMilestones = c.SeenMilestones.Union(fresh).ToList());
        }

        private void Click_YearInReview(object sender, RoutedEventArgs e)
        {
            new YearInReview(YearSummary.LoadCurrent()) { Owner = this }.ShowDialog();
        }

        private void Click_Close(object sender, RoutedEventArgs e) => Close();

        private void Window_Closed(object? sender, EventArgs e) =>
            _mainOverlay.OnStatsClose();
    }

    /// <summary>
    /// Row DTO bound by <c>StatRowTemplate</c> in Stats.xaml. Pre-formats
    /// the count in the constructor so the XAML template doesn't need a
    /// value converter just to insert thousands separators.
    /// </summary>
    public sealed class StatRow
    {
        public string Name { get; }
        public long Count { get; }
        public string CountFormatted { get; }

        public StatRow(string name, long count)
        {
            Name = name;
            Count = count;
            CountFormatted = count.ToString("N0", CultureInfo.CurrentCulture);
        }
    }
}
