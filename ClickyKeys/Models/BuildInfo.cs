namespace ClickyKeys
{
    /// <summary>
    /// Build-time constants that must NOT be overridable by the user's
    /// <c>config.json</c>. Anything the user could otherwise tamper with to
    /// silently suppress an update check — or pretend to be running a
    /// different channel — lives here and is baked into the binary.
    ///
    /// <para>
    /// To produce a non-dev build, change <see cref="Distribution"/> before
    /// shipping (or wrap it in <c>#if DISTRO_STORE</c> / <c>#if DISTRO_GITHUB</c>
    /// preprocessor directives if the same source tree has to produce
    /// multiple distribution artifacts).
    /// </para>
    /// </summary>
    public static class BuildInfo
    {
        public const DistributionType Distribution = DistributionType.dev;

        /// <summary>
        /// Version baked into this build. Compared at startup against the
        /// version persisted in <c>config.json</c>; when this constant is
        /// strictly greater than the config value an update is detected, the
        /// changelog is shown and the config is bumped to match. Bump this
        /// every release alongside <c>FileVersion</c>/<c>AssemblyVersion</c>
        /// in the .csproj.
        /// </summary>
        public const string Version = "2.4.4";

        /// <summary>
        /// When <c>true</c>, the first launch after an update replays the
        /// tutorial once — even for users who already completed it (i.e. it
        /// overrides <c>Configuration.ShowTutorial == false</c>). The tutorial
        /// opens after the changelog window is closed, so the two don't compete
        /// for attention, and finishing it marks the tutorial as seen again.
        ///
        /// <para>
        /// Turn this on for releases that meaningfully change the tutorial or
        /// the features it walks through; leave it off for routine updates so
        /// returning users aren't shown the walkthrough again.
        /// </para>
        /// </summary>
        public const bool ForceTutorialOnUpdate = true;

        /// <summary>
        /// API base URLs in priority order: <see cref="ApiClient"/> starts with
        /// the first one and falls back to the next when it stops responding.
        /// Each is a scheme, a host and an optional path prefix, with no
        /// trailing slash; endpoint paths such as <c>/api/releases.php</c> are
        /// appended to it.
        /// Baked in here rather than read from <c>config.json</c> so a user
        /// can't redirect the app's traffic, and chosen by build channel so a
        /// shipped build can't accidentally point at staging.
        ///
        /// <para>
        /// The old clickykeys.fun domain stays here as the fallback on purpose.
        /// Every host listed must serve the same backend and database and share
        /// the same <c>MESSAGES_CURSOR_SECRET</c>. Never let a domain on this
        /// list lapse: its next owner would receive this build's API traffic.
        /// </para>
        /// </summary>
        public static readonly string[] ApiBaseUrls = Distribution == DistributionType.dev
            ? ["https://staging.hobbyclickies.com/clickykeys", "https://staging.clickykeys.fun"]
            : ["https://hobbyclickies.com/clickykeys", "https://clickykeys.fun"];
    }
}
