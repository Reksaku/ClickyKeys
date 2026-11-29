using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace ClickyKeys
{
    /// <summary>What a preview draws: a grid and the panel labels in grid
    /// order (empty string = unassigned panel).</summary>
    public sealed record LayoutPreview(int Rows, int Columns, IReadOnlyList<string> Labels)
    {
        public static LayoutPreview From(PanelTemplate template) =>
            new(template.Rows, template.Columns, template.Panels.Select(p => p.Description).ToList());

        /// <summary>Labels of the first <paramref name="rows"/> × <paramref name="columns"/>
        /// panels of a profile, in the order the main window lays them out.</summary>
        public static LayoutPreview From(PanelState state, int rows, int columns)
        {
            var labels = state.Panels
                .Take(rows * columns)
                .Select(Label)
                .ToList();
            return new LayoutPreview(rows, columns, labels);
        }

        /// <summary>A panel's own label; a bound key without one shows its key
        /// name; unassigned panels are empty.</summary>
        private static string Label(PanelsSettings p)
        {
            if (p.Input == InputType.None)
                return "";
            if (!string.IsNullOrWhiteSpace(p.Description))
                return p.Description;
            return p.Input == InputType.Key && p.KeyCode != Key.None ? p.KeyCode.ToString() : "";
        }
    }

    /// <summary>
    /// Reads saved profiles for the previews in <see cref="ProfileLoader"/>.
    /// Read-only on purpose: unlike <see cref="AppearanceService.Load"/>, a
    /// broken file is reported as null and never rewritten with defaults.
    /// </summary>
    public static class ProfilePreviewReader
    {
        private static readonly JsonSerializerOptions StyleOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        private static readonly JsonSerializerOptions PanelsOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };

        /// <summary>The style profile at <paramref name="path"/>, or null if
        /// it is missing or not a readable style profile.</summary>
        public static AppearanceConfiguration? TryReadStyle(string path)
        {
            try
            {
                var style = JsonSerializer.Deserialize<AppearanceConfiguration>(File.ReadAllText(path), StyleOptions);
                if (style == null)
                    return null;
                style.KeysFontAppearance ??= new FontAppearance();
                style.ValuesFontAppearance ??= new FontAppearance();
                return style;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TryReadStyle({path}) failed: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// The layout profile at <paramref name="path"/>, or null if it is
        /// missing or unreadable. A legacy profile without its own grid is
        /// shown in <paramref name="fallbackRows"/> × <paramref name="fallbackColumns"/>,
        /// the grid the app gives it when it is loaded.
        /// </summary>
        public static LayoutPreview? TryReadLayout(string path, int fallbackRows, int fallbackColumns)
        {
            try
            {
                var state = JsonSerializer.Deserialize<PanelState>(File.ReadAllText(path), PanelsOptions);
                if (state == null)
                    return null;
                state.Panels ??= new List<PanelsSettings>();

                int rows = state.HasGrid ? state.GridRows!.Value : fallbackRows;
                int columns = state.HasGrid ? state.GridColumns!.Value : fallbackColumns;
                return LayoutPreview.From(state, rows, columns);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TryReadLayout({path}) failed: {ex.Message}");
                return null;
            }
        }
    }
}
