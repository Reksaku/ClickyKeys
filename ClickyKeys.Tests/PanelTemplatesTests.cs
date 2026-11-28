using System.Linq;
using System.Windows.Input;
using Xunit;

namespace ClickyKeys.Tests
{
    public class PanelTemplatesTests
    {
        [Fact]
        public void AllTemplatesFitTheirGridAndHaveNoDuplicateBindings()
        {
            Assert.Empty(PanelTemplates.Validate());
        }

        [Fact]
        public void TemplateIdsAreUnique()
        {
            var ids = PanelTemplates.All.Select(t => t.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }

        [Fact]
        public void BuildPanelStatePadsToAllSlotsWithSequentialIndexes()
        {
            foreach (var template in PanelTemplates.All)
            {
                var state = template.BuildPanelState();

                Assert.Equal(PanelTemplates.PanelSlots, state.Panels.Count);
                Assert.Equal(Enumerable.Range(0, PanelTemplates.PanelSlots), state.Panels.Select(p => p.Index));

                for (int i = template.Panels.Count; i < PanelTemplates.PanelSlots; i++)
                {
                    Assert.Equal(InputType.None, state.Panels[i].Input);
                    Assert.Equal(Key.None, state.Panels[i].KeyCode);
                }
            }
        }

        [Fact]
        public void BuildPanelStateDoesNotShareInstancesWithTheCatalogue()
        {
            var template = PanelTemplates.All[0];
            var state = template.BuildPanelState();
            state.Panels[0].Description = "changed";

            Assert.NotEqual("changed", template.Panels[0].Description);
        }

        [Fact]
        public void ExactlyOneFeaturedTemplateAndItPreselectsTheAnniversaryStyle()
        {
            var featured = Assert.Single(PanelTemplates.All, t => t.Featured);
            Assert.Equal(StylePresets.AnniversaryId, featured.StyleId);
        }

        [Fact]
        public void EveryTemplateStyleIdNamesAnExistingStyle()
        {
            foreach (var template in PanelTemplates.All.Where(t => t.StyleId != null))
                Assert.NotNull(StylePresets.Find(template.StyleId));
        }
    }
}
