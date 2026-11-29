using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ClickyKeys
{
    /// <summary>
    /// Draws the miniature panel grids used by the template / style gallery
    /// (<see cref="TemplatesWindow"/>) and the saved-profile picker
    /// (<see cref="ProfileLoader"/>): one tile per panel with its label in the
    /// keys colour and a sample count in the values colour.
    /// </summary>
    public static class ProfilePreview
    {
        private const double TileWidth = 56;
        private const double TileHeight = 36;

        /// <summary>Fixed preview height, so cards in one row line up whatever
        /// the grid size (larger grids are scaled down to fit).</summary>
        public const double Height = 2 * (TileHeight + 4) + 12;

        public static FrameworkElement Build(LayoutPreview layout, AppearanceConfiguration colors)
        {
            Brush panel = ParseBrush(colors.PanelsColor, Colors.White);
            Brush keys = ParseBrush(colors.KeysTextColor, Colors.IndianRed);
            Brush values = ParseBrush(colors.ValuesTextColor, Colors.SlateGray);
            double panelOpacity = Math.Clamp(colors.PanelOpacity, 0, 100) / 100.0;

            Brush bg = colors.IsBackgroundRainbow
                ? new LinearGradientBrush(new GradientStopCollection
                  {
                      new(Color.FromRgb(0xFF, 0x52, 0x52), 0.0),
                      new(Color.FromRgb(0xFF, 0xB3, 0x47), 0.2),
                      new(Color.FromRgb(0xFF, 0xEB, 0x3B), 0.4),
                      new(Color.FromRgb(0x4C, 0xD9, 0x64), 0.6),
                      new(Color.FromRgb(0x42, 0xA5, 0xF5), 0.8),
                      new(Color.FromRgb(0xAB, 0x47, 0xBC), 1.0),
                  }, 0)
                : ParseBrush(colors.BackgroundColor, Colors.LightSteelBlue);

            var keysFont = colors.KeysFontAppearance ?? new FontAppearance();
            var valuesFont = colors.ValuesFontAppearance ?? new FontAppearance();

            int rows = Math.Clamp(layout.Rows, PanelState.MinGrid, PanelState.MaxGrid);
            int columns = Math.Clamp(layout.Columns, PanelState.MinGrid, PanelState.MaxGrid);

            var grid = new UniformGrid
            {
                Rows = rows,
                Columns = columns,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            int total = rows * columns;
            for (int i = 0; i < total; i++)
            {
                string label = i < layout.Labels.Count ? layout.Labels[i] : "";
                bool empty = string.IsNullOrEmpty(label);

                var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                content.Children.Add(new TextBlock
                {
                    Text = label,
                    Foreground = keys,
                    FontFamily = keysFont.FontFamily,
                    FontWeight = keysFont.IsBold ? FontWeights.Bold : FontWeights.SemiBold,
                    FontSize = 10,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
                if (!empty)
                {
                    content.Children.Add(new TextBlock
                    {
                        // Varied sample counts so the values colour reads as numbers.
                        Text = (128 + i * 37 % 211).ToString(),
                        Foreground = values,
                        FontFamily = valuesFont.FontFamily,
                        FontWeight = valuesFont.IsBold ? FontWeights.Bold : FontWeights.Normal,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    });
                }

                grid.Children.Add(new Border
                {
                    Width = TileWidth,
                    Height = TileHeight,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    Child = new Grid
                    {
                        Children =
                        {
                            // Fill and text are separate so panel opacity only
                            // fades the fill, as in the real panels.
                            new Border
                            {
                                CornerRadius = new CornerRadius(4),
                                Background = panel,
                                Opacity = panelOpacity * (empty ? 0.45 : 1.0),
                            },
                            content,
                        },
                    },
                });
            }

            return new Border
            {
                Background = bg,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6),
                Height = Height,
                Child = new Viewbox
                {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Child = grid,
                },
            };
        }

        /// <summary>Same-size placeholder for a profile file that could not be read.</summary>
        public static FrameworkElement BuildUnavailable()
        {
            var text = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8),
            };
            text.SetResourceReference(TextBlock.TextProperty, "ProfileLoader_Unreadable");
            text.SetResourceReference(TextBlock.ForegroundProperty, "MaterialDesignBodyLight");

            var box = new Border
            {
                CornerRadius = new CornerRadius(6),
                Height = Height,
                BorderThickness = new Thickness(1),
                Child = text,
            };
            box.SetResourceReference(Border.BorderBrushProperty, "MaterialDesignDivider");
            return box;
        }

        private static Brush ParseBrush(string? value, Color fallback)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            }
            catch { }
            return new SolidColorBrush(fallback);
        }
    }
}
