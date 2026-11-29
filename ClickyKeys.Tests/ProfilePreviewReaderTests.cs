using System;
using System.IO;
using System.Linq;
using System.Windows.Input;
using Xunit;

namespace ClickyKeys.Tests
{
    public sealed class ProfilePreviewReaderTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ClickyKeysPreviewTests_" + Guid.NewGuid().ToString("N"));

        public ProfilePreviewReaderTests() => Directory.CreateDirectory(_dir);

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }

        private string Write(string name, string content)
        {
            var path = Path.Combine(_dir, name);
            File.WriteAllText(path, content);
            return path;
        }

        // ---- Styles ----

        [Fact]
        public void ReadsAStyleProfile()
        {
            var path = Write("Dark.json", """
                {
                  "background_color": "#FF101010",
                  "panels_color": "#FF202020",
                  "keys_text_color": "#FFFFFFFF",
                  "values_text_color": "#FFFFD54F",
                  "panel_opacity": 75,
                  "background_rainbow": true,
                  "keys_font": { "font_family": "Bahnschrift", "font_size": 30, "is_bold": true }
                }
                """);

            var style = ProfilePreviewReader.TryReadStyle(path);

            Assert.NotNull(style);
            Assert.Equal("#FF101010", style!.BackgroundColor);
            Assert.Equal("#FFFFD54F", style.ValuesTextColor);
            Assert.Equal(75, style.PanelOpacity);
            Assert.True(style.IsBackgroundRainbow);
            Assert.Equal("Bahnschrift", style.KeysFontAppearance.FontFamily.Source);
            Assert.True(style.KeysFontAppearance.IsBold);
            Assert.NotNull(style.ValuesFontAppearance);   // missing in the file → defaults
        }

        [Fact]
        public void StyleRoundTripsThroughTheAppsOwnSaveFormat()
        {
            var original = StylePresets.Find("Neon")!.ApplyTo(new AppearanceConfiguration());
            var path = Path.Combine(_dir, "Neon.json");
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(original));

            var read = ProfilePreviewReader.TryReadStyle(path)!;

            Assert.Equal(original.BackgroundColor, read.BackgroundColor);
            Assert.Equal(original.KeysTextColor, read.KeysTextColor);
            Assert.Equal("Bahnschrift", read.ValuesFontAppearance.FontFamily.Source);
        }

        [Theory]
        [InlineData("{ not json")]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("[1, 2, 3]")]
        public void BrokenStyleFileGivesNullAndIsLeftUntouched(string content)
        {
            var path = Write("Broken.json", content);

            Assert.Null(ProfilePreviewReader.TryReadStyle(path));
            Assert.Equal(content, File.ReadAllText(path));   // never rewritten with defaults
        }

        [Fact]
        public void MissingStyleFileGivesNull()
        {
            Assert.Null(ProfilePreviewReader.TryReadStyle(Path.Combine(_dir, "nope.json")));
        }

        // ---- Layouts ----

        private static PanelState State(int? rows, int? cols, params PanelsSettings[] panels)
        {
            var state = new PanelState { GridRows = rows, GridColumns = cols };
            state.Panels.AddRange(panels);
            return state;
        }

        private string WriteLayout(string name, PanelState state)
        {
            // Same format PanelsService writes (enums as strings); not using
            // PanelsService itself, whose constructor touches %AppData%.
            var path = Path.Combine(_dir, name);
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(state, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            }));
            return path;
        }

        [Fact]
        public void ReadsALayoutWithItsOwnGrid()
        {
            var path = WriteLayout("CS.json", State(2, 3,
                new PanelsSettings { Index = 0, Input = InputType.Key, KeyCode = Key.W, Description = "Fwd" },
                new PanelsSettings { Index = 1, Input = InputType.MouseLeft, Description = "Shoot" },
                new PanelsSettings { Index = 2, Input = InputType.None, Description = "ignored" },
                new PanelsSettings { Index = 3, Input = InputType.Key, KeyCode = Key.R, Description = "" }));

            var layout = ProfilePreviewReader.TryReadLayout(path, 9, 9);

            Assert.NotNull(layout);
            Assert.Equal(2, layout!.Rows);
            Assert.Equal(3, layout.Columns);
            Assert.Equal(new[] { "Fwd", "Shoot", "", "R" }, layout.Labels);
        }

        [Fact]
        public void LegacyLayoutWithoutGridUsesTheFallbackGrid()
        {
            var path = WriteLayout("Old.json", State(null, null,
                new PanelsSettings { Index = 0, Input = InputType.Key, KeyCode = Key.A, Description = "A" }));

            var layout = ProfilePreviewReader.TryReadLayout(path, 2, 4)!;

            Assert.Equal(2, layout.Rows);
            Assert.Equal(4, layout.Columns);
        }

        [Fact]
        public void OutOfRangeGridIsTreatedAsMissing()
        {
            var path = WriteLayout("Weird.json", State(0, 50));

            var layout = ProfilePreviewReader.TryReadLayout(path, 3, 3)!;

            Assert.Equal(3, layout.Rows);
            Assert.Equal(3, layout.Columns);
        }

        [Fact]
        public void LabelsAreLimitedToTheGrid()
        {
            var panels = Enumerable.Range(0, 20)
                .Select(i => new PanelsSettings { Index = i, Input = InputType.Key, KeyCode = Key.A + i, Description = $"P{i}" })
                .ToArray();
            var path = WriteLayout("Big.json", State(1, 4, panels));

            var layout = ProfilePreviewReader.TryReadLayout(path, 9, 9)!;

            Assert.Equal(new[] { "P0", "P1", "P2", "P3" }, layout.Labels);
        }

        [Theory]
        [InlineData("{ broken")]
        [InlineData("")]
        [InlineData("\"just a string\"")]
        public void BrokenLayoutFileGivesNullAndIsLeftUntouched(string content)
        {
            var path = Write("Broken.json", content);

            Assert.Null(ProfilePreviewReader.TryReadLayout(path, 2, 4));
            Assert.Equal(content, File.ReadAllText(path));
        }

        [Fact]
        public void TemplateProfilesAreReadBackAsTheirTemplate()
        {
            foreach (var template in PanelTemplates.All)
            {
                var path = WriteLayout(template.PanelsFileName, template.BuildPanelState());

                var layout = ProfilePreviewReader.TryReadLayout(path, 9, 9)!;

                Assert.Equal(LayoutPreview.From(template).Labels,
                             layout.Labels.Take(template.Panels.Count));
                Assert.Equal(template.Rows, layout.Rows);
                Assert.Equal(template.Columns, layout.Columns);
            }
        }
    }
}
