using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace ClickyKeys.Tests
{
    /// <summary>
    /// The grid size moved from the appearance profile into the panels profile.
    /// These tests pin the on-disk format so legacy files keep loading and
    /// older builds can still read files written by this one.
    /// </summary>
    public class PanelStateGridTests
    {
        // Same shape as PanelsService's serializer options.
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private const string LegacyJson = """
            {
              "version": "2.4.4",
              "panels": [
                { "Index": 0, "KeyCode": "W", "Input": "Key", "GamepadButton": -1, "Description": "W" },
                { "Index": 1, "KeyCode": "None", "Input": "MouseLeft", "GamepadButton": -1, "Description": "LMB" }
              ]
            }
            """;

        [Fact]
        public void LegacyProfileWithoutGridLoadsAndReportsNoGrid()
        {
            var state = JsonSerializer.Deserialize<PanelState>(LegacyJson, Options)!;

            Assert.Equal(2, state.Panels.Count);
            Assert.Equal(InputType.MouseLeft, state.Panels[1].Input);
            Assert.Null(state.GridRows);
            Assert.Null(state.GridColumns);
            Assert.False(state.HasGrid);
        }

        [Fact]
        public void ProfileWithoutGridIsWrittenWithoutGridKeys()
        {
            var json = JsonSerializer.Serialize(new PanelState { Version = "2.4.4" }, Options);

            Assert.DoesNotContain("grid_rows", json);
            Assert.DoesNotContain("grid_columns", json);
        }

        [Fact]
        public void GridRoundTripsThroughJson()
        {
            var json = JsonSerializer.Serialize(new PanelState { GridRows = 3, GridColumns = 2 }, Options);
            var back = JsonSerializer.Deserialize<PanelState>(json, Options)!;

            Assert.Contains("\"grid_rows\": 3", json);
            Assert.Contains("\"grid_columns\": 2", json);
            Assert.Equal(3, back.GridRows);
            Assert.Equal(2, back.GridColumns);
            Assert.True(back.HasGrid);
        }

        [Theory]
        [InlineData(0, 4)]
        [InlineData(2, 11)]
        [InlineData(-1, -1)]
        public void OutOfRangeGridIsIgnored(int rows, int columns)
        {
            var state = new PanelState { GridRows = rows, GridColumns = columns };
            Assert.False(state.HasGrid);
        }

        [Fact]
        public void HalfSpecifiedGridIsIgnored()
        {
            Assert.False(new PanelState { GridRows = 2 }.HasGrid);
            Assert.False(new PanelState { GridColumns = 2 }.HasGrid);
        }

        [Fact]
        public void TemplatesWriteTheirGridIntoThePanelsProfile()
        {
            foreach (var template in PanelTemplates.All)
            {
                var state = template.BuildPanelState();
                Assert.Equal(template.Rows, state.GridRows);
                Assert.Equal(template.Columns, state.GridColumns);
                Assert.True(state.HasGrid);
            }
        }
    }
}
