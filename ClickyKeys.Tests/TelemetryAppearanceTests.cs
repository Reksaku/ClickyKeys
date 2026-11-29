using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using Xunit;

namespace ClickyKeys.Tests
{
    public class TelemetryAppearanceTests
    {
        private static AppearanceConfiguration Picked(string styleId) =>
            StylePresets.Find(styleId)!.ApplyTo(new AppearanceConfiguration());

        // ---- Built-in style profiles ----

        [Fact]
        public void UnmodifiedBuiltInStyleIsNotCountedAsCustomised()
        {
            foreach (var style in StylePresets.All)
            {
                var d = TelemetryService.DescribeAppearance(style.FileName, style.ApplyTo(new AppearanceConfiguration()));

                Assert.Equal(style.Id, d.StyleId);
                Assert.False(d.ColorsCustomized, style.Id);
                Assert.False(d.FontsCustomized, style.Id);
                Assert.False(d.StyleCustomized, style.Id);
            }
        }

        [Fact]
        public void ChangingAColourAfterPickingAStyleCountsAsCustomised()
        {
            var neon = Picked("Neon");
            neon.KeysTextColor = "#FF00FF00";

            var d = TelemetryService.DescribeAppearance("Style - Neon.json", neon);

            Assert.Equal("Neon", d.StyleId);
            Assert.True(d.ColorsCustomized);
            Assert.False(d.FontsCustomized);
            Assert.True(d.StyleCustomized);
        }

        [Fact]
        public void ChangingTheFontAfterPickingAStyleCountsAsFontCustomised()
        {
            var dark = Picked("Dark");
            dark.ValuesFontAppearance.FontFamily = new FontFamily("Consolas");

            var d = TelemetryService.DescribeAppearance("Style - Dark.json", dark);

            Assert.False(d.ColorsCustomized);
            Assert.True(d.FontsCustomized);
            Assert.True(d.StyleCustomized);
        }

        [Fact]
        public void ChangingOnlyPanelOpacityMarksTheStyleCustomisedButNotColoursOrFonts()
        {
            var cream = Picked("Cream");
            cream.PanelOpacity = 30;

            var d = TelemetryService.DescribeAppearance("Style - Cream.json", cream);

            Assert.False(d.ColorsCustomized);
            Assert.False(d.FontsCustomized);
            Assert.True(d.StyleCustomized);
        }

        [Fact]
        public void TurningRainbowOffOnTheRainbowStyleCountsAsColourChange()
        {
            var rainbow = Picked("Rainbow");
            rainbow.IsBackgroundRainbow = false;

            Assert.True(TelemetryService.DescribeAppearance("Style - Rainbow.json", rainbow).ColorsCustomized);
        }

        [Fact]
        public void HexCaseDoesNotMatter()
        {
            var blue = Picked("Blue");
            blue.BackgroundColor = blue.BackgroundColor.ToLowerInvariant();

            Assert.False(TelemetryService.DescribeAppearance("Style - Blue.json", blue).ColorsCustomized);
        }

        [Fact]
        public void FullPathToAStyleProfileIsRecognised()
        {
            var d = TelemetryService.DescribeAppearance(@"C:\Users\x\AppData\Roaming\ClickyKeys\settings\Style - Chroma.json", Picked("Chroma"));
            Assert.Equal("Chroma", d.StyleId);
        }

        // ---- Other profiles: the pre-2.5.0 meaning ----

        [Fact]
        public void DefaultProfileIsNotCustomisedAndHasNoStyle()
        {
            var d = TelemetryService.DescribeAppearance("default settings.json", new AppearanceConfiguration());

            Assert.Null(d.StyleId);
            Assert.Null(d.StyleCustomized);
            Assert.False(d.ColorsCustomized);
            Assert.False(d.FontsCustomized);
        }

        [Fact]
        public void OwnProfileWithChangedColoursIsCustomised()
        {
            var own = new AppearanceConfiguration { BackgroundColor = "#FF000000" };

            var d = TelemetryService.DescribeAppearance("My stream.json", own);

            Assert.Null(d.StyleId);
            Assert.True(d.ColorsCustomized);
            Assert.False(d.FontsCustomized);
        }

        [Fact]
        public void BuiltInStyleColoursSavedUnderAnotherNameCountAsCustomised()
        {
            // Saved with "Save As" under a new name: no longer the picked
            // style, so it is the user's own look.
            var d = TelemetryService.DescribeAppearance("Copy of neon.json", Picked("Neon"));

            Assert.Null(d.StyleId);
            Assert.True(d.ColorsCustomized);
        }

        [Fact]
        public void ItalicKeysCountAsFontCustomisation()
        {
            var own = new AppearanceConfiguration();
            own.KeysFontAppearance.IsItalic = true;

            Assert.True(TelemetryService.DescribeAppearance("default settings.json", own).FontsCustomized);
        }

        // ---- StylePresets.FromProfileFileName ----

        [Theory]
        [InlineData("Style - Neon.json", "Neon")]
        [InlineData("style - neon.JSON", "Neon")]
        [InlineData(@"settings\Style - Anniversary.json", "Anniversary")]
        [InlineData("Style - Unknown.json", null)]
        [InlineData("Neon.json", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void FromProfileFileNameMatchesOnlyBuiltInStyleFiles(string? file, string? expected)
        {
            Assert.Equal(expected, StylePresets.FromProfileFileName(file)?.Id);
        }

        // ---- Wire format ----

        private static readonly JsonSerializerOptions WireOptions =
            new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        [Fact]
        public void NewFieldsAreOmittedWhenUnknown()
        {
            var json = JsonSerializer.Serialize(new TelemetryFeatureSnapshot(), WireOptions);

            Assert.DoesNotContain("template_id", json);
            Assert.DoesNotContain("onboarding_gallery", json);
            Assert.DoesNotContain("style_id", json);
            Assert.DoesNotContain("style_customized", json);
            Assert.DoesNotContain("first_seen_date", json);
            Assert.Contains("\"colors_customized\":false", json);   // existing fields unchanged
        }

        [Fact]
        public void NewFieldsUseTheDocumentedNames()
        {
            var json = JsonSerializer.Serialize(new TelemetryFeatureSnapshot
            {
                TemplateId = "Shooter",
                OnboardingGallery = "applied",
                StyleId = "Neon",
                StyleCustomized = true,
                FirstSeenDate = "2025-11-28",
            }, WireOptions);

            Assert.Contains("\"template_id\":\"Shooter\"", json);
            Assert.Contains("\"onboarding_gallery\":\"applied\"", json);
            Assert.Contains("\"style_id\":\"Neon\"", json);
            Assert.Contains("\"style_customized\":true", json);
            Assert.Contains("\"first_seen_date\":\"2025-11-28\"", json);
        }

        [Fact]
        public void ConfigFieldsUseTheDocumentedNames()
        {
            var json = JsonSerializer.Serialize(new Configuration { LastTemplateId = "MOBA", OnboardingGallery = "skipped" });

            Assert.Contains("\"last_template_id\":\"MOBA\"", json);
            Assert.Contains("\"onboarding_gallery\":\"skipped\"", json);
        }
    }
}
