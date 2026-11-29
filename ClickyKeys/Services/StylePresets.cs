using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace ClickyKeys
{
    /// <summary>
    /// A ready-made colour style shown in the style step of the gallery
    /// (<see cref="TemplatesWindow"/>). A style only changes colours, fonts
    /// and panel opacity — never the grid or the panel size — so any style
    /// fits any layout. Applying it writes a regular appearance profile.
    /// </summary>
    public sealed class StylePreset
    {
        /// <summary>Stable id, also used for the profile file name.</summary>
        public required string Id { get; init; }

        public required string NameKey { get; init; }
        public required string DescriptionKey { get; init; }

        public required string BackgroundColor { get; init; }
        public required string PanelsColor { get; init; }
        public required string KeysTextColor { get; init; }
        public required string ValuesTextColor { get; init; }

        /// <summary>Panel fill opacity in percent (0–100).</summary>
        public int PanelOpacity { get; init; } = 90;

        public bool Rainbow { get; init; }

        /// <summary>Font family for both labels and values. Every style sets
        /// its own font, so the result never depends on the previous style.
        /// Font sizes are kept: they follow the user's panel size.</summary>
        public required string FontFamily { get; init; }

        /// <summary>Bold labels and values.</summary>
        public bool Bold { get; init; } = true;

        /// <summary>Highlighted in the gallery (the anniversary style).</summary>
        public bool Featured { get; init; }

        /// <summary>File name of the appearance profile this style writes.</summary>
        public string FileName => $"Style - {Id}.json";

        /// <summary>
        /// Returns a new profile: <paramref name="current"/> with this style's
        /// colours, fonts and panel opacity. Grid, panel size, window and
        /// background opacity and rainbow speed are kept from
        /// <paramref name="current"/>; the input is not modified.
        /// </summary>
        public AppearanceConfiguration ApplyTo(AppearanceConfiguration current) => new()
        {
            Localization = current.Localization,
            Version = BuildInfo.Version,
            GridRows = current.GridRows,
            GridColumns = current.GridColumns,
            PanelWidth = current.PanelWidth,
            PanelHeight = current.PanelHeight,
            WindowOpacity = current.WindowOpacity,
            BackgroundOpacity = current.BackgroundOpacity,
            RainbowSpeedSeconds = current.RainbowSpeedSeconds,

            BackgroundColor = BackgroundColor,
            PanelsColor = PanelsColor,
            KeysTextColor = KeysTextColor,
            ValuesTextColor = ValuesTextColor,
            PanelOpacity = PanelOpacity,
            IsBackgroundRainbow = Rainbow,

            KeysFontAppearance = StyledFont(current.KeysFontAppearance),
            ValuesFontAppearance = StyledFont(current.ValuesFontAppearance),
        };

        private FontAppearance StyledFont(FontAppearance source) => new()
        {
            FontFamily = new FontFamily(FontFamily),
            FontSize = source.FontSize,
            IsBold = Bold,
            IsItalic = source.IsItalic,
            IsUnderline = source.IsUnderline,
        };
    }

    /// <summary>Built-in style catalogue offered after picking a layout on
    /// first launch, and later from Appearance ▸ Style ▸ Browse styles.</summary>
    public static class StylePresets
    {
        public const string AnniversaryId = "Anniversary";

        /// <summary>Fonts a style may use: all ship with Windows 10 and 11,
        /// so a style never falls back to a random font.</summary>
        public static readonly IReadOnlySet<string> WindowsFonts =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Segoe UI", "Bahnschrift", "Consolas", "Arial", "Verdana" };

        public static IReadOnlyList<StylePreset> All { get; } =
        [
            new()
            {
                Id = AnniversaryId,
                NameKey = "Styles_Anniversary_Name", DescriptionKey = "Styles_Anniversary_Desc",
                BackgroundColor = "#FF1B1933", PanelsColor = "#FF2E2A57",
                KeysTextColor = "#FFFFC94D", ValuesTextColor = "#FFFFF4D6",
                PanelOpacity = 90,
                FontFamily = "Segoe UI",
                Featured = true,
            },
            new()
            {
                Id = "Dark",
                NameKey = "Styles_Dark_Name", DescriptionKey = "Styles_Dark_Desc",
                BackgroundColor = "#FF1E1F24", PanelsColor = "#FF2D2F36",
                KeysTextColor = "#FF9AA4B5", ValuesTextColor = "#FFF2F4F8",
                PanelOpacity = 95,
                FontFamily = "Segoe UI",
            },
            new()
            {
                Id = "Cream",
                NameKey = "Styles_Cream_Name", DescriptionKey = "Styles_Cream_Desc",
                BackgroundColor = "#FFF2E6CF", PanelsColor = "#FFFFFAF0",
                KeysTextColor = "#FFC2703D", ValuesTextColor = "#FF6B5A4B",
                PanelOpacity = 90,
                FontFamily = "Verdana",
            },
            new()
            {
                Id = "Blue",
                NameKey = "Styles_Blue_Name", DescriptionKey = "Styles_Blue_Desc",
                BackgroundColor = "#FF1565C0", PanelsColor = "#FFE8F1FC",
                KeysTextColor = "#FF1E6FD0", ValuesTextColor = "#FF0D3C78",
                PanelOpacity = 95,
                FontFamily = "Segoe UI",
            },
            new()
            {
                Id = "Orange",
                NameKey = "Styles_Orange_Name", DescriptionKey = "Styles_Orange_Desc",
                BackgroundColor = "#FFF57C2B", PanelsColor = "#FFFFF4EA",
                KeysTextColor = "#FFE0601A", ValuesTextColor = "#FF5D3A22",
                PanelOpacity = 95,
                FontFamily = "Segoe UI",
            },
            new()
            {
                Id = "Neon",
                NameKey = "Styles_Neon_Name", DescriptionKey = "Styles_Neon_Desc",
                BackgroundColor = "#FF0A0A12", PanelsColor = "#FF161626",
                KeysTextColor = "#FF22E8FF", ValuesTextColor = "#FFFF4FD8",
                PanelOpacity = 95,
                FontFamily = "Bahnschrift",
            },
            new()
            {
                Id = "Chroma",
                NameKey = "Styles_Chroma_Name", DescriptionKey = "Styles_Chroma_Desc",
                // Broadcast chroma green; solid panels so nothing green bleeds through.
                BackgroundColor = "#FF00B140", PanelsColor = "#FF141414",
                KeysTextColor = "#FFFFFFFF", ValuesTextColor = "#FFFFD54F",
                PanelOpacity = 100,
                FontFamily = "Segoe UI",
            },
            new()
            {
                Id = "Rainbow",
                NameKey = "Styles_Rainbow_Name", DescriptionKey = "Styles_Rainbow_Desc",
                BackgroundColor = "#FF6A5ACD", PanelsColor = "#FF15151F",
                KeysTextColor = "#FFFFFFFF", ValuesTextColor = "#FFFFE082",
                PanelOpacity = 85,
                FontFamily = "Bahnschrift",
                Rainbow = true,
            },
        ];

        public static StylePreset? Find(string? id) =>
            id == null ? null : All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));

        /// <summary>The style whose profile file is <paramref name="fileName"/>
        /// ("Style - Neon.json", with or without a directory), or null for any
        /// other appearance profile.</summary>
        public static StylePreset? FromProfileFileName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return null;
            var name = System.IO.Path.GetFileName(fileName);
            return All.FirstOrDefault(s => string.Equals(s.FileName, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Self-check used by tests.</summary>
        public static IEnumerable<string> Validate()
        {
            foreach (var s in All)
            {
                foreach (var (name, value) in new[]
                {
                    ("background", s.BackgroundColor), ("panels", s.PanelsColor),
                    ("keys", s.KeysTextColor), ("values", s.ValuesTextColor),
                })
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^#[0-9A-F]{8}$"))
                        yield return $"{s.Id}: {name} colour '{value}' is not #AARRGGBB";
                }

                if (s.PanelOpacity is < 0 or > 100)
                    yield return $"{s.Id}: panel opacity {s.PanelOpacity} out of range";

                if (!WindowsFonts.Contains(s.FontFamily))
                    yield return $"{s.Id}: font '{s.FontFamily}' does not ship with Windows";
            }
        }
    }
}
