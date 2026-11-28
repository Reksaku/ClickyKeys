using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace ClickyKeys.Tests
{
    public class StylePresetsTests
    {
        private static AppearanceConfiguration UserProfile() => new()
        {
            GridRows = 3,
            GridColumns = 5,
            PanelWidth = 240,
            PanelHeight = 130,
            WindowOpacity = 70,
            BackgroundOpacity = 25,
            PanelOpacity = 40,
            RainbowSpeedSeconds = 3,
            IsBackgroundRainbow = true,
            KeysFontAppearance = new FontAppearance { FontFamily = new FontFamily("Georgia"), FontSize = 28, IsBold = false, IsItalic = true },
            ValuesFontAppearance = new FontAppearance { FontFamily = new FontFamily("Georgia"), FontSize = 44, IsBold = false },
        };

        [Fact]
        public void CatalogueIsValid()
        {
            Assert.Empty(StylePresets.Validate());
        }

        [Fact]
        public void CatalogueHasTheAgreedStylesWithUniqueIds()
        {
            var ids = StylePresets.All.Select(s => s.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.Equal(
                new[] { "Anniversary", "Blue", "Chroma", "Cream", "Dark", "Neon", "Orange", "Rainbow" },
                ids.OrderBy(i => i, StringComparer.Ordinal));
        }

        [Fact]
        public void ExactlyOneFeaturedStyleAndItIsTheAnniversary()
        {
            var featured = Assert.Single(StylePresets.All, s => s.Featured);
            Assert.Equal(StylePresets.AnniversaryId, featured.Id);
        }

        [Fact]
        public void OnlyTheRainbowStyleAnimatesTheBackground()
        {
            Assert.Equal("Rainbow", Assert.Single(StylePresets.All, s => s.Rainbow).Id);
        }

        [Fact]
        public void ApplyToKeepsLayoutSizeAndWindowSettings()
        {
            var current = UserProfile();
            foreach (var style in StylePresets.All)
            {
                var result = style.ApplyTo(current);

                Assert.Equal(3, result.GridRows);
                Assert.Equal(5, result.GridColumns);
                Assert.Equal(240, result.PanelWidth);
                Assert.Equal(130, result.PanelHeight);
                Assert.Equal(70, result.WindowOpacity);
                Assert.Equal(25, result.BackgroundOpacity);
                Assert.Equal(3, result.RainbowSpeedSeconds);
                Assert.Equal(28, result.KeysFontAppearance.FontSize);
                Assert.Equal(44, result.ValuesFontAppearance.FontSize);
                Assert.True(result.KeysFontAppearance.IsItalic);
            }
        }

        [Fact]
        public void ApplyToSetsTheStyleColoursOpacityAndRainbow()
        {
            var current = UserProfile();
            foreach (var style in StylePresets.All)
            {
                var result = style.ApplyTo(current);

                Assert.Equal(style.BackgroundColor, result.BackgroundColor);
                Assert.Equal(style.PanelsColor, result.PanelsColor);
                Assert.Equal(style.KeysTextColor, result.KeysTextColor);
                Assert.Equal(style.ValuesTextColor, result.ValuesTextColor);
                Assert.Equal(style.PanelOpacity, result.PanelOpacity);
                Assert.Equal(style.Rainbow, result.IsBackgroundRainbow);
            }
        }

        [Fact]
        public void ApplyToSetsTheStyleFontWhateverTheCurrentFont()
        {
            var current = UserProfile();
            foreach (var style in StylePresets.All)
            {
                var result = style.ApplyTo(current);
                Assert.Equal(style.FontFamily, result.KeysFontAppearance.FontFamily.Source);
                Assert.Equal(style.FontFamily, result.ValuesFontAppearance.FontFamily.Source);
                Assert.Equal(style.Bold, result.KeysFontAppearance.IsBold);
                Assert.Equal(style.Bold, result.ValuesFontAppearance.IsBold);
            }
        }

        [Fact]
        public void ApplyingTwoStylesInARowEqualsApplyingTheSecondOnly()
        {
            var current = UserProfile();
            var cream = StylePresets.Find("Cream")!;
            var viaNeon = cream.ApplyTo(StylePresets.Find("Neon")!.ApplyTo(current));
            var direct = cream.ApplyTo(current);

            Assert.Equal(direct.KeysFontAppearance.FontFamily.Source, viaNeon.KeysFontAppearance.FontFamily.Source);
            Assert.Equal(direct.ValuesFontAppearance.IsBold, viaNeon.ValuesFontAppearance.IsBold);
            Assert.Equal(direct.BackgroundColor, viaNeon.BackgroundColor);
            Assert.Equal(direct.IsBackgroundRainbow, viaNeon.IsBackgroundRainbow);
        }

        [Fact]
        public void ApplyToDoesNotModifyTheCurrentProfile()
        {
            var current = UserProfile();
            var result = StylePresets.Find("Dark")!.ApplyTo(current);
            result.KeysFontAppearance.FontSize = 99;

            Assert.Equal("#FFC6D3E1", current.BackgroundColor);
            Assert.Equal(40, current.PanelOpacity);
            Assert.Equal("Georgia", current.KeysFontAppearance.FontFamily.Source);
            Assert.Equal(28, current.KeysFontAppearance.FontSize);
            Assert.NotSame(current.ValuesFontAppearance, result.ValuesFontAppearance);
        }

        [Fact]
        public void FileNamesAreValidAndDistinctFromTemplateProfiles()
        {
            foreach (var style in StylePresets.All)
            {
                Assert.Equal(-1, style.FileName.IndexOfAny(Path.GetInvalidFileNameChars()));
                Assert.StartsWith("Style - ", style.FileName);
                Assert.EndsWith(".json", style.FileName);
            }
        }

        [Fact]
        public void StyleFontsAreInstalledOnThisMachine()
        {
            var installed = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var font in StylePresets.All.Select(s => s.FontFamily).Distinct())
                Assert.Contains(font, installed);
        }

        [Fact]
        public void EveryNameAndDescriptionKeyExistsInEnglish()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ClickyKeys.sln")))
                dir = dir.Parent;
            Assert.NotNull(dir);

            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var keys = XDocument.Load(Path.Combine(dir!.FullName, "ClickyKeys", "Resources", "Strings.en.xaml"))
                .Root!.Elements().Select(e => (string?)e.Attribute(x + "Key")).ToHashSet();

            foreach (var style in StylePresets.All)
            {
                Assert.Contains(style.NameKey, keys);
                Assert.Contains(style.DescriptionKey, keys);
            }
            Assert.Contains("Styles_KeepCurrent_Name", keys);
            Assert.Contains("Appearance_BrowseStyles", keys);
        }
    }
}
