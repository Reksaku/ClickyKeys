using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ClickyKeys
{
    /// <summary>Applies a template chosen in <see cref="TemplatesWindow"/>.
    /// Implemented by MainWindow, which owns the live panels and appearance.</summary>
    public interface ITemplateHost
    {
        void ApplyTemplate(PanelTemplate template);
    }

    /// <summary>
    /// Gallery of built-in starting layouts (<see cref="PanelTemplates"/>).
    /// Shown once on first launch and reachable later from More ▸ Templates.
    /// Picking a card only selects it; nothing changes until "Use template".
    /// </summary>
    public partial class TemplatesWindow : Window
    {
        private readonly ITemplateHost _host;
        private readonly AppearanceConfiguration _current;
        private readonly Dictionary<PanelTemplate, Border> _cards = new();
        private PanelTemplate? _selected;

        public TemplatesWindow(ITemplateHost host, AppearanceConfiguration currentAppearance)
        {
            _host = host;
            _current = currentAppearance;

            InitializeComponent();

            foreach (var template in PanelTemplates.All)
                CardsGrid.Children.Add(BuildCard(template));

            // WPF's CenterOwner misplaces first-run dialogs; see WindowPlacement.
            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        private Border BuildCard(PanelTemplate template)
        {
            var stack = new StackPanel();

            stack.Children.Add(BuildPreview(template));

            var title = new TextBlock
            {
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 2),
                TextWrapping = TextWrapping.Wrap,
            };
            title.SetResourceReference(TextBlock.TextProperty, template.NameKey);

            var header = new DockPanel();
            if (template.Featured)
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x4D)),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(6, 8, 0, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var badgeText = new TextBlock
                {
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x19, 0x33)),
                };
                badgeText.SetResourceReference(TextBlock.TextProperty, "Templates_NewBadge");
                badge.Child = badgeText;
                DockPanel.SetDock(badge, Dock.Right);
                header.Children.Add(badge);
            }
            header.Children.Add(title);
            stack.Children.Add(header);

            var desc = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            };
            desc.SetResourceReference(TextBlock.TextProperty, template.DescriptionKey);
            desc.SetResourceReference(TextBlock.ForegroundProperty, "MaterialDesignBodyLight");
            stack.Children.Add(desc);

            var card = new Border
            {
                Child = stack,
                Padding = new Thickness(10),
                Margin = new Thickness(6),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
            };
            card.SetResourceReference(Border.BorderBrushProperty, "MaterialDesignDivider");
            card.MouseLeftButtonUp += (_, _) => Select(template);
            card.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2)
                {
                    Select(template);
                    Apply();
                }
            };

            _cards[template] = card;
            return card;
        }

        /// <summary>
        /// Miniature of the grid: one tile per panel, coloured with the
        /// template's theme or — for layout-only templates — the user's
        /// current colours, since those are kept when the template is applied.
        /// </summary>
        private FrameworkElement BuildPreview(PanelTemplate template)
        {
            var colors = template.Theme ?? _current;
            Brush bg = ParseBrush(colors.BackgroundColor, Colors.LightSteelBlue);
            Brush panel = ParseBrush(colors.PanelsColor, Colors.White);
            Brush keys = ParseBrush(colors.KeysTextColor, Colors.IndianRed);

            const double maxWidth = 250;
            double tileWidth = Math.Min(56, (maxWidth - 8) / template.Columns - 4);
            double tileHeight = Math.Max(22, tileWidth * 0.55);

            var grid = new UniformGrid
            {
                Rows = template.Rows,
                Columns = template.Columns,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            int total = template.Rows * template.Columns;
            for (int i = 0; i < total; i++)
            {
                string label = i < template.Panels.Count ? template.Panels[i].Description : "";
                grid.Children.Add(new Border
                {
                    Width = tileWidth,
                    Height = tileHeight,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    Background = panel,
                    Opacity = string.IsNullOrEmpty(label) ? 0.45 : 1.0,
                    Child = new TextBlock
                    {
                        Text = label,
                        Foreground = keys,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                });
            }

            return new Border
            {
                Background = bg,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6),
                Height = 2 * (Math.Max(22, Math.Min(56, (maxWidth - 8) / 4 - 4) * 0.55) + 4) + 12,
                Child = new Viewbox
                {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Child = grid,
                },
            };
        }

        private static Brush ParseBrush(string value, Color fallback)
        {
            try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }
            catch { return new SolidColorBrush(fallback); }
        }

        private void Select(PanelTemplate template)
        {
            _selected = template;
            foreach (var (t, card) in _cards)
            {
                if (ReferenceEquals(t, template))
                    card.SetResourceReference(Border.BorderBrushProperty, "PrimaryHueMidBrush");
                else
                    card.SetResourceReference(Border.BorderBrushProperty, "MaterialDesignDivider");
            }
            ApplyButton.IsEnabled = true;
        }

        private void Apply()
        {
            if (_selected == null)
                return;

            _host.ApplyTemplate(_selected);
            Close();
        }

        private void Click_Apply(object sender, RoutedEventArgs e) => Apply();

        private void Click_Skip(object sender, RoutedEventArgs e) => Close();
    }
}
