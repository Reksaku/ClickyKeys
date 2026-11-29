using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Input;

namespace ClickyKeys
{
    /// <summary>
    /// DRAFT — opt-in, two-tier product-usage telemetry.
    ///
    /// Separate from <see cref="KeyStatsService"/> and
    /// <see cref="UptimeStatsService"/> on purpose: those two are LOCAL-ONLY
    /// (data never leaves the machine — see their headers and
    /// Info_PrivacyText1). This service is the one and only component that
    /// talks to a ClickyKeys server about *the user*, so it is kept small,
    /// isolated, and easy to audit.
    ///
    /// Consent has three states (<see cref="TelemetryLevel"/>), not a plain
    /// on/off:
    /// <list type="bullet">
    /// <item><c>null</c> (not <see cref="TelemetryLevel"/> — the config field
    /// itself is nullable) — not asked yet. This service stays silent;
    /// MainWindow shows ConsentDialog and writes the answer.</item>
    /// <item><see cref="TelemetryLevel.None"/> — opted out. Every send below
    /// is a no-op.</item>
    /// <item><see cref="TelemetryLevel.Basic"/> — sends the identity fields
    /// (anonymous id, app version, distribution, OS version, UI language)
    /// PLUS two single aggregate numbers: <c>total_input_events</c> (the SUM
    /// of key presses + mouse clicks + wheel ticks + gamepad presses — one
    /// number, not a per-category breakdown) and <c>total_uptime_seconds</c>.
    /// No per-category split and no feature-usage detail at this tier — that
    /// stays Full-only, see below.</item>
    /// <item><see cref="TelemetryLevel.Full"/> — sends everything Basic
    /// sends, PLUS a feature-usage snapshot built by
    /// <see cref="BuildFeatureSnapshot"/> (which repeats the same counters
    /// broken down per category, alongside feature-configuration fields).
    /// Every field in that snapshot is
    /// deliberately a count, a boolean, or a small enum-like value — never
    /// free text the user typed (panel descriptions/labels are excluded on
    /// purpose), never a raw color/font value tied back to a person, never a
    /// file path, never per-key identity. The goal is "are panels being
    /// configured, are display modes being used, are shortcuts being
    /// customized, are the numbers roughly sane" — not "what does this
    /// specific user do."</item>
    /// </list>
    ///
    /// What is deliberately NEVER sent at either tier: key/mouse input
    /// content, window titles, file paths, panel descriptions/labels, exact
    /// color values, or anything else the user typed or chose as a custom
    /// name. Aggregate counts (e.g. total key presses) are fine — they carry
    /// the same privacy shape as the already-local-only KeyStatsService
    /// totals; WHICH keys were pressed is not fine and is never sent.
    ///
    /// Failure handling: matches SponsorshipService — swallow every
    /// exception (no internet, DNS failure, 5xx, timeout) and log to Debug
    /// only. Telemetry must never surface an error to the user or affect app
    /// behaviour.
    /// </summary>
    public sealed class TelemetryService
    {
        // Seeded once from config at startup (App.OnStartup), then flipped
        // live by Settings whenever the user changes the level. volatile so
        // a change made on the UI thread is visible to the fire-and-forget
        // send task without an explicit lock.
        private volatile TelemetryLevel _level = TelemetryLevel.None;

        /// <summary>Current consent level this instance will honour.</summary>
        public TelemetryLevel Level => _level;

        /// <summary>
        /// Seeds the initial state from persisted config. Call once before
        /// any send is attempted (no side effects, no network call).
        /// </summary>
        public void ConfigureCollecting(TelemetryLevel level) => _level = level;

        /// <summary>
        /// Runtime change from Settings → Data Collection, or from the
        /// first-run ConsentDialog. Takes effect for the NEXT send attempt.
        /// </summary>
        public void SetCollecting(TelemetryLevel level) => _level = level;

        /// <summary>
        /// Fire-and-forget "app_start" event. Safe to call unconditionally
        /// from App.OnStartup — it checks the current level itself and
        /// returns immediately when it's None, so callers don't need to
        /// guard the call site.
        /// </summary>
        public void SendAppStartAsync()
        {
            if (_level == TelemetryLevel.None) return;

            // Deliberately not awaited by the caller: startup must never
            // wait on network I/O. Exceptions are caught inside the task so
            // an unobserved-task-exception can't crash the process.
            _ = Task.Run(async () =>
            {
                try
                {
                    var cfg = ConfigStore.Load();
                    var level = cfg.TelemetryLevel ?? TelemetryLevel.None;
                    if (level == TelemetryLevel.None) return; // re-check latest persisted value

                    var userId = EnsureUserId(cfg);

                    // Aggregate counters — sent at BOTH tiers (Basic and
                    // Full). Basic gets only these two numbers: one summed
                    // total across all input categories (never a per-category
                    // split — that stays Full-only inside Feature) plus total
                    // uptime. Read directly off disk, same as
                    // BuildFeatureSnapshot below, so this is correct even
                    // when no MainWindow is open yet.
                    var (keyPresses, mouseClicks, wheelTicks, gamepadPresses) = ReadKeyStatsTotals();
                    var totalInputEvents = keyPresses + mouseClicks + wheelTicks + gamepadPresses;
                    var totalUptimeSeconds = ReadUptimeTotalSeconds();

                    var payload = new TelemetryEvent
                    {
                        UserId = userId,
                        AppVersion = BuildInfo.Version,
                        Distribution = BuildInfo.Distribution.ToString(),
                        OsVersion = Environment.OSVersion.VersionString,
                        Language = LocalizationManager.CurrentLanguage,
                        EventType = "app_start",
                        TimestampUtc = DateTime.UtcNow,
                        Level = level.ToString().ToLowerInvariant(),
                        TotalInputEvents = totalInputEvents,
                        TotalUptimeSeconds = totalUptimeSeconds,
                    };

                    // Full tier additionally attaches the feature-usage
                    // snapshot. Built fresh from on-disk config/profile files
                    // every send — no dependency on MainWindow's live state,
                    // so this works the same whether or not a window exists
                    // yet.
                    if (level == TelemetryLevel.Full)
                        payload.Feature = BuildFeatureSnapshot(cfg);

                    var json = JsonSerializer.Serialize(payload,
                        new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });

                    // DRAFT endpoint — see TELEMETRY_BACKEND.md for the
                    // server-side plan (accepts an optional "feature" object
                    // for Full).
                    await ApiClient.Default.PostJsonAsync("/api/telemetry.php", json).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"TelemetryService.SendAppStartAsync failed: {ex}");
                }
            });
        }

        /// <summary>
        /// Returns the persisted anonymous id, generating and persisting a
        /// fresh one on first use. Called only on the path where consent is
        /// already known to be Basic or Full, so an id is never generated
        /// for a user who hasn't opted into at least Basic.
        /// </summary>
        private static string EnsureUserId(Configuration cfg)
        {
            if (!string.IsNullOrWhiteSpace(cfg.TelemetryUserId))
                return cfg.TelemetryUserId;

            var id = Guid.NewGuid().ToString("N");
            ConfigStore.Update(c => c.TelemetryUserId = id);
            return id;
        }

        /// <summary>
        /// Builds the Full-tier feature-usage snapshot. Every field here was
        /// picked to answer "is this feature being used / configured / does
        /// it look correct" without ever carrying anything the user typed or
        /// anything that identifies them beyond the same anonymous id Basic
        /// already sends. Reads straight from the on-disk profile files
        /// (appearance + panels + config), independent of whether a window
        /// is open — see the services' own Load() methods, unchanged here.
        ///
        /// Deliberately EXCLUDED, and why:
        /// <list type="bullet">
        /// <item>Panel <c>Description</c> / assigned key identity — free
        /// text / potentially personal ("Girlfriend's stream key" is an
        /// extreme but real example of what a user could type there).</item>
        /// <item>Exact color hex values — not risky on their own, but add no
        /// signal over "customized: yes/no" for the stated goal, so there's
        /// no reason to widen the payload for them.</item>
        /// <item>Exact assigned shortcut keys — same reasoning; only whether
        /// they differ from the F11/F12 defaults is sent.</item>
        /// </list>
        /// </summary>
        private static TelemetryFeatureSnapshot BuildFeatureSnapshot(Configuration cfg)
        {
            var snapshot = new TelemetryFeatureSnapshot();

            // ---- Appearance (grid, colors, fonts, rainbow) ----------------
            try
            {
                var appearance = new AppearanceService(cfg.AppearanceProfile).Load();

                snapshot.GridRows = appearance.GridRows;
                snapshot.GridColumns = appearance.GridColumns;
                snapshot.PanelWidth = appearance.PanelWidth;
                snapshot.PanelHeight = appearance.PanelHeight;

                var described = DescribeAppearance(cfg.AppearanceProfile, appearance);
                snapshot.ColorsCustomized = described.ColorsCustomized;
                snapshot.FontsCustomized = described.FontsCustomized;
                snapshot.StyleId = described.StyleId;
                snapshot.StyleCustomized = described.StyleCustomized;

                snapshot.RainbowBackgroundEnabled = appearance.IsBackgroundRainbow;
                snapshot.RainbowSpeedSeconds = appearance.RainbowSpeedSeconds;
            }
            catch (Exception ex) { Debug.WriteLine($"BuildFeatureSnapshot appearance failed: {ex}"); }

            // ---- Panels (layout shape only, never description/key identity) --
            try
            {
                // Point at the user's ACTIVE panels profile (cfg.PanelsProfile),
                // not the constructor's "default panels.json" — mirrors how
                // MainWindow resolves the active profile at startup.
                var panelsService = new PanelsService();
                var panelsPath = Path.Combine(PanelsService.PanelsDirectory, cfg.PanelsProfile);
                if (!File.Exists(panelsPath))
                    panelsPath = Path.Combine(PanelsService.PanelsDirectory, PanelsService.DefaultProfileFileName);
                panelsService.SetActivePath(panelsPath);

                var panels = panelsService.Load();
                var configured = panels.Panels.Where(p => p.Input != InputType.None).ToList();

                // The grid now belongs to the panels profile; legacy profiles
                // without one keep the appearance-profile value set above.
                if (panels.HasGrid)
                {
                    snapshot.GridRows = panels.GridRows!.Value;
                    snapshot.GridColumns = panels.GridColumns!.Value;
                }

                snapshot.PanelsConfiguredCount = configured.Count;
                snapshot.PanelsUsingKeyInput = configured.Count(p => p.Input == InputType.Key);
                snapshot.PanelsUsingMouseInput = configured.Count(p =>
                    p.Input is InputType.MouseLeft or InputType.MouseRight or InputType.MouseMiddle
                        or InputType.MouseXButton1 or InputType.MouseXButton2);
                snapshot.PanelsUsingWheelInput = configured.Count(p =>
                    p.Input is InputType.MouseWheelUp or InputType.MouseWheelDown
                        or InputType.MouseWheelLeft or InputType.MouseWheelRight);
                snapshot.PanelsUsingGamepadInput = configured.Count(p => p.Input == InputType.Gamepad);
            }
            catch (Exception ex) { Debug.WriteLine($"BuildFeatureSnapshot panels failed: {ex}"); }

            // ---- Usage settings --------------------------------------------
            snapshot.GamepadTriggerThreshold = cfg.GamepadTriggerThreshold;
            snapshot.AutostartEnabled = SafeIsAutostartEnabled();
            snapshot.StartMinimized = cfg.StartMinimized;
            snapshot.ShortcutsCustomized = cfg.ResetKey != Key.F12 || cfg.ToggleToolbarKey != Key.F11;
            snapshot.TutorialCompleted = cfg.ShowTutorial == false;

            // ---- Onboarding / anniversary features (2.5.0) ----------------
            // Catalogue ids only (built-in template names), never anything
            // the user typed; the date is day-granular, for cohorts.
            snapshot.TemplateId = cfg.LastTemplateId;
            snapshot.OnboardingGallery = cfg.OnboardingGallery;
            snapshot.FirstSeenDate = ReadFirstSeenUtc()?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

            // ---- Aggregate counters (same privacy shape as the already
            // local-only KeyStatsService/UptimeStatsService totals — see
            // their headers). Read directly off disk so this works
            // regardless of whether those services are running in-process. --
            var (keyPresses, mouseClicks, wheelTicks, gamepadPresses) = ReadKeyStatsTotals();
            snapshot.TotalKeyPresses = keyPresses;
            snapshot.TotalMouseClicks = mouseClicks;
            snapshot.TotalWheelTicks = wheelTicks;
            snapshot.TotalGamepadPresses = gamepadPresses;
            snapshot.TotalUptimeSeconds = ReadUptimeTotalSeconds();

            return snapshot;
        }

        /// <summary>Result of <see cref="DescribeAppearance"/>.</summary>
        internal readonly record struct AppearanceDescription(
            bool ColorsCustomized, bool FontsCustomized, string? StyleId, bool? StyleCustomized);

        /// <summary>
        /// How the active style profile relates to the built-in looks.
        /// <para>
        /// <c>colors_customized</c> / <c>fonts_customized</c> keep their
        /// pre-2.5.0 meaning, "the user changed colours / fonts themselves":
        /// they compare against the picked built-in style when the active
        /// profile is one ("Style - Neon.json"), otherwise against the app
        /// defaults. Without this, merely picking a style in the gallery would
        /// count as customising and break the before/after comparison.
        /// </para>
        /// <para>
        /// <c>style_id</c> is the picked built-in style (null for any other
        /// profile); <c>style_customized</c> says whether it was edited after
        /// picking (colours, fonts or panel opacity).
        /// </para>
        /// </summary>
        internal static AppearanceDescription DescribeAppearance(string? profileFileName, AppearanceConfiguration appearance)
        {
            static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

            var keys = appearance.KeysFontAppearance ?? new FontAppearance();
            var values = appearance.ValuesFontAppearance ?? new FontAppearance();
            bool decorated = keys.IsItalic || keys.IsUnderline;

            var preset = StylePresets.FromProfileFileName(profileFileName);
            if (preset != null)
            {
                bool colors =
                    !Same(appearance.BackgroundColor, preset.BackgroundColor) ||
                    !Same(appearance.PanelsColor, preset.PanelsColor) ||
                    !Same(appearance.KeysTextColor, preset.KeysTextColor) ||
                    !Same(appearance.ValuesTextColor, preset.ValuesTextColor) ||
                    appearance.IsBackgroundRainbow != preset.Rainbow;

                bool fonts =
                    !Same(keys.FontFamily?.Source, preset.FontFamily) ||
                    !Same(values.FontFamily?.Source, preset.FontFamily) ||
                    keys.IsBold != preset.Bold ||
                    decorated;

                return new AppearanceDescription(colors, fonts, preset.Id,
                    colors || fonts || appearance.PanelOpacity != preset.PanelOpacity);
            }

            var defaults = new AppearanceConfiguration();
            bool customColors =
                !Same(appearance.BackgroundColor, defaults.BackgroundColor) ||
                !Same(appearance.PanelsColor, defaults.PanelsColor) ||
                !Same(appearance.KeysTextColor, defaults.KeysTextColor) ||
                !Same(appearance.ValuesTextColor, defaults.ValuesTextColor);

            bool customFonts =
                !Same(keys.FontFamily?.Source, defaults.KeysFontAppearance.FontFamily.Source) ||
                !Same(values.FontFamily?.Source, defaults.ValuesFontAppearance.FontFamily.Source) ||
                keys.IsBold != defaults.KeysFontAppearance.IsBold ||
                decorated;

            return new AppearanceDescription(customColors, customFonts, null, null);
        }

        /// <summary>
        /// Earliest "first recorded" date of the local statistics (the same
        /// start date the year-in-review card uses). Read straight from disk:
        /// this runs on a background task, so it does not touch the live
        /// services. Null when neither file has one yet.
        /// </summary>
        private static DateTime? ReadFirstSeenUtc()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClickyKeys");
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            DateTime? earliest = null;

            void Consider(DateTime value)
            {
                if (value != default && (earliest == null || value < earliest))
                    earliest = value;
            }

            try
            {
                var keys = Path.Combine(dir, "keystats.json");
                if (File.Exists(keys))
                    Consider(JsonSerializer.Deserialize<KeyStatsSnapshot>(File.ReadAllText(keys), opts)?.FirstRecordedUtc ?? default);
            }
            catch (Exception ex) { Debug.WriteLine($"TelemetryService first-seen (keys) failed: {ex.Message}"); }

            try
            {
                var uptime = Path.Combine(dir, "uptime.json");
                if (File.Exists(uptime))
                    Consider(JsonSerializer.Deserialize<UptimeSnapshot>(File.ReadAllText(uptime), opts)?.FirstRecordedUtc ?? default);
            }
            catch (Exception ex) { Debug.WriteLine($"TelemetryService first-seen (uptime) failed: {ex.Message}"); }

            return earliest;
        }

        private static bool SafeIsAutostartEnabled()
        {
            try { return AutostartService.IsEnabled(); }
            catch (Exception ex) { Debug.WriteLine($"BuildFeatureSnapshot autostart failed: {ex}"); return false; }
        }

        /// <summary>
        /// Best-effort read of keystats.json's four cumulative totals.
        /// Independent of the live KeyStatsService instance/lock — this is
        /// telemetry, not the source of truth, so a slightly-stale read (up
        /// to the service's own 30s save interval) is fine, and a missing or
        /// unreadable file just yields zeros rather than throwing.
        /// </summary>
        private static (long keys, long mouse, long wheel, long gamepad) ReadKeyStatsTotals()
        {
            try
            {
                var path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ClickyKeys", "keystats.json");
                if (!File.Exists(path)) return (0, 0, 0, 0);

                var snap = JsonSerializer.Deserialize<KeyStatsSnapshot>(
                    File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (snap is null) return (0, 0, 0, 0);

                return (snap.TotalKeyPresses, snap.TotalMouseClicks, snap.TotalWheelTicks, snap.TotalGamepadPresses);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TelemetryService.ReadKeyStatsTotals failed: {ex}");
                return (0, 0, 0, 0);
            }
        }

        /// <summary>Best-effort read of uptime.json's cumulative total, same reasoning as above.</summary>
        private static long ReadUptimeTotalSeconds()
        {
            try
            {
                var path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ClickyKeys", "uptime.json");
                if (!File.Exists(path)) return 0;

                var snap = JsonSerializer.Deserialize<UptimeSnapshot>(
                    File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return snap?.TotalSeconds ?? 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TelemetryService.ReadUptimeTotalSeconds failed: {ex}");
                return 0;
            }
        }
    }

    /// <summary>
    /// Wire format POSTed to telemetry.php. <see cref="Feature"/> is present
    /// only for the Full tier (omitted entirely for Basic — see the
    /// JsonIgnoreCondition on the serializer options in SendAppStartAsync).
    /// </summary>
    public sealed class TelemetryEvent
    {
        [JsonPropertyName("user_id")]
        public string UserId { get; set; } = string.Empty;

        [JsonPropertyName("app_version")]
        public string AppVersion { get; set; } = string.Empty;

        [JsonPropertyName("distribution")]
        public string Distribution { get; set; } = string.Empty;

        [JsonPropertyName("os_version")]
        public string OsVersion { get; set; } = string.Empty;

        [JsonPropertyName("language")]
        public string Language { get; set; } = string.Empty;

        [JsonPropertyName("event_type")]
        public string EventType { get; set; } = string.Empty;

        [JsonPropertyName("timestamp_utc")]
        public DateTime TimestampUtc { get; set; }

        /// <summary>"basic" or "full" — lets the backend validate/branch on
        /// whether a "feature" object should be expected.</summary>
        [JsonPropertyName("level")]
        public string Level { get; set; } = "basic";

        /// <summary>
        /// Sent at BOTH tiers (Basic and Full). A single summed total across
        /// every input category (key presses + mouse clicks + wheel ticks +
        /// gamepad presses) — deliberately never a per-category breakdown at
        /// this level; that detail is Full-only, inside <see cref="Feature"/>.
        /// </summary>
        [JsonPropertyName("total_input_events")]
        public long TotalInputEvents { get; set; }

        /// <summary>Sent at BOTH tiers (Basic and Full). Cumulative app uptime in seconds.</summary>
        [JsonPropertyName("total_uptime_seconds")]
        public long TotalUptimeSeconds { get; set; }

        [JsonPropertyName("feature")]
        public TelemetryFeatureSnapshot? Feature { get; set; }
    }

    /// <summary>
    /// Full-tier-only feature-usage snapshot. See
    /// <see cref="TelemetryService.BuildFeatureSnapshot"/> for exactly what
    /// each field means and what was deliberately left out.
    /// </summary>
    public sealed class TelemetryFeatureSnapshot
    {
        [JsonPropertyName("grid_rows")]
        public int GridRows { get; set; }

        [JsonPropertyName("grid_columns")]
        public int GridColumns { get; set; }

        [JsonPropertyName("panel_width")]
        public int PanelWidth { get; set; }

        [JsonPropertyName("panel_height")]
        public int PanelHeight { get; set; }

        [JsonPropertyName("colors_customized")]
        public bool ColorsCustomized { get; set; }

        [JsonPropertyName("fonts_customized")]
        public bool FontsCustomized { get; set; }

        [JsonPropertyName("rainbow_background_enabled")]
        public bool RainbowBackgroundEnabled { get; set; }

        [JsonPropertyName("rainbow_speed_seconds")]
        public int RainbowSpeedSeconds { get; set; }

        [JsonPropertyName("panels_configured_count")]
        public int PanelsConfiguredCount { get; set; }

        [JsonPropertyName("panels_using_key_input")]
        public int PanelsUsingKeyInput { get; set; }

        [JsonPropertyName("panels_using_mouse_input")]
        public int PanelsUsingMouseInput { get; set; }

        [JsonPropertyName("panels_using_wheel_input")]
        public int PanelsUsingWheelInput { get; set; }

        [JsonPropertyName("panels_using_gamepad_input")]
        public int PanelsUsingGamepadInput { get; set; }

        [JsonPropertyName("gamepad_trigger_threshold")]
        public int GamepadTriggerThreshold { get; set; }

        [JsonPropertyName("autostart_enabled")]
        public bool AutostartEnabled { get; set; }

        [JsonPropertyName("start_minimized")]
        public bool StartMinimized { get; set; }

        [JsonPropertyName("shortcuts_customized")]
        public bool ShortcutsCustomized { get; set; }

        [JsonPropertyName("tutorial_completed")]
        public bool TutorialCompleted { get; set; }

        [JsonPropertyName("total_key_presses")]
        public long TotalKeyPresses { get; set; }

        [JsonPropertyName("total_mouse_clicks")]
        public long TotalMouseClicks { get; set; }

        [JsonPropertyName("total_wheel_ticks")]
        public long TotalWheelTicks { get; set; }

        [JsonPropertyName("total_gamepad_presses")]
        public long TotalGamepadPresses { get; set; }

        [JsonPropertyName("total_uptime_seconds")]
        public long TotalUptimeSeconds { get; set; }

        // ---- Added in 2.5.0 (omitted when null) ---------------------------

        /// <summary>Last built-in template applied from the gallery
        /// (PanelTemplate.Id, e.g. "Shooter"); null = never.</summary>
        [JsonPropertyName("template_id")]
        public string? TemplateId { get; set; }

        /// <summary>How the automatic first-run gallery ended: "applied" or
        /// "skipped"; null = not shown automatically (pre-2.5.0 users).</summary>
        [JsonPropertyName("onboarding_gallery")]
        public string? OnboardingGallery { get; set; }

        /// <summary>Built-in style of the active style profile
        /// (StylePreset.Id, e.g. "Neon"); null = any other profile.</summary>
        [JsonPropertyName("style_id")]
        public string? StyleId { get; set; }

        /// <summary>Whether the built-in style was edited after picking it;
        /// null when <see cref="StyleId"/> is null.</summary>
        [JsonPropertyName("style_customized")]
        public bool? StyleCustomized { get; set; }

        /// <summary>Day the local statistics started (yyyy-MM-dd, UTC), the
        /// user's cohort; null when unknown.</summary>
        [JsonPropertyName("first_seen_date")]
        public string? FirstSeenDate { get; set; }
    }
}
