using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace ClickyKeys.Tests
{
    /// <summary>
    /// Every language file must carry exactly the English key set with the
    /// same {n} placeholders — a missing key silently falls back to English
    /// and a dropped placeholder breaks string.Format at runtime.
    /// </summary>
    public class LocalizationTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string ResourcesDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ClickyKeys.sln")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir!.FullName, "ClickyKeys", "Resources");
        }

        private static Dictionary<string, string> Load(string lang)
        {
            var doc = XDocument.Load(Path.Combine(ResourcesDir(), $"Strings.{lang}.xaml"));
            return doc.Root!.Elements()
                .Where(e => e.Name.LocalName == "String")
                .ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);
        }

        private static IEnumerable<string> Placeholders(string s) =>
            Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(v => v);

        public static IEnumerable<object[]> Languages() =>
            LocalizationManager.SupportedLanguages.Where(l => l != "en").Select(l => new object[] { l });

        [Theory]
        [MemberData(nameof(Languages))]
        public void LanguageFileHasExactlyTheEnglishKeys(string lang)
        {
            var en = Load("en");
            var other = Load(lang);

            Assert.Empty(en.Keys.Except(other.Keys));   // missing translations
            Assert.Empty(other.Keys.Except(en.Keys));   // stale / misspelled keys
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void PlaceholdersMatchEnglish(string lang)
        {
            var en = Load("en");
            var other = Load(lang);

            var broken = en.Where(kv => other.ContainsKey(kv.Key)
                                        && !Placeholders(kv.Value).SequenceEqual(Placeholders(other[kv.Key])))
                           .Select(kv => kv.Key)
                           .ToList();
            Assert.Empty(broken);
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void NoEmptyTranslations(string lang)
        {
            Assert.Empty(Load(lang).Where(kv => string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key));
        }

        [Fact]
        public void EveryShippedFileIsASupportedLanguage()
        {
            var files = Directory.GetFiles(ResourcesDir(), "Strings.*.xaml")
                .Select(f => Path.GetFileNameWithoutExtension(f).Substring("Strings.".Length));
            Assert.Equal(LocalizationManager.SupportedLanguages.OrderBy(l => l), files.OrderBy(l => l));
        }

        [Theory]
        [InlineData("ja-JP", "ja")]
        [InlineData("ko-KR", "ko")]
        [InlineData("tr-TR", "tr")]
        [InlineData("hu-HU", "hu")]
        [InlineData("ru-RU", "ru")]
        [InlineData("cs-CZ", "cs")]
        [InlineData("zh-CN", "zh-CN")]
        [InlineData("zh-SG", "zh-CN")]
        [InlineData("zh-TW", "zh-CN")]
        [InlineData("zh-Hans-CN", "zh-CN")]
        [InlineData("zh", "zh-CN")]
        [InlineData("pl-PL", "pl")]
        [InlineData("pt-BR", "pt-BR")]
        [InlineData("vi-VN", "en")]
        public void SystemLanguagesMapToShippedFiles(string system, string expected)
        {
            Assert.Equal(expected, LocalizationManager.Normalize(system));
        }
    }
}
