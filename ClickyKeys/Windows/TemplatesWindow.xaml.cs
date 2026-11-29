using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <param name="style">Style picked in the second step; null keeps
        /// the current colours and fonts.</param>
        void ApplyTemplate(PanelTemplate template, StylePreset? style);

        /// <summary>Grid and labels of the active panels profile, used to
        /// preview styles on the user's own layout.</summary>
        LayoutPreview CurrentLayout { get; }
    }

    /// <summary>
    /// Gallery of built-in starting points. On first launch (and from
    /// More ▸ Templates) it has two steps: a layout (<see cref="PanelTemplates"/>)
    /// and then a style (<see cref="StylePresets"/>) previewed on that layout.
    /// From Appearance ▸ Style it opens straight on the style step, previewed
    /// on the user's current layout. Picking a card only selects it; nothing
    /// changes until the footer's main button.
    /// </summary>
    public partial class TemplatesWindow : Window
    {
        private enum Step { Layout, Style }

        private readonly ITemplateHost? _host;
        private readonly Action<StylePreset>? _onStylePicked;
        private readonly AppearanceConfiguration _current;
        private readonly LayoutPreview? _fixedLayout;
        private readonly bool _stylesOnly;

        private readonly Dictionary<object, Border> _cards = new();
        private Step _step;
        private PanelTemplate? _selectedTemplate;

        // Style step selection. _styleChosen distinguishes "Keep current"
        // (chosen, preset null) from nothing selected yet.
        private StylePreset? _selectedStyle;
        private bool _styleChosen;

        /// <summary>Marker object for the "Keep current" style card.</summary>
        private static readonly object KeepCurrentCard = new();

        /// <summary>Full gallery: layout step, then style step.</summary>
        public TemplatesWindow(ITemplateHost host, AppearanceConfiguration currentAppearance)
        {
            _host = host;
            _current = currentAppearance;

            InitializeComponent();
            ShowLayoutStep();

            // WPF's CenterOwner misplaces first-run dialogs; see WindowPlacement.
            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        /// <summary>Style step only, previewed on <paramref name="layout"/>.
        /// <paramref name="onPicked"/> runs when the user confirms a style.</summary>
        public TemplatesWindow(LayoutPreview layout, AppearanceConfiguration currentAppearance, Action<StylePreset> onPicked)
        {
            _fixedLayout = layout;
            _current = currentAppearance;
            _onStylePicked = onPicked;
            _stylesOnly = true;

            InitializeComponent();
            SkipButton.SetResourceReference(ContentProperty, "Common_Cancel");
            ShowStyleStep();

            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        // ---- Steps ----

        private void ShowLayoutStep()
        {
            _step = Step.Layout;
            _cards.Clear();
            CardsGrid.Children.Clear();
            CardsGrid.Columns = 2;

            SetResourceReference(TitleProperty, "Templates_Title");
            HeaderText.SetResourceReference(TextBlock.TextProperty, "Templates_Title");
            SubtitleText.SetResourceReference(TextBlock.TextProperty, "Templates_Subtitle");
            HintText.SetResourceReference(TextBlock.TextProperty, "Templates_Hint");
            ApplyButton.SetResourceReference(ContentProperty, "Templates_Next");
            BackButton.Visibility = Visibility.Collapsed;
            SkipButton.Visibility = Visibility.Visible;

            foreach (var template in PanelTemplates.All)
            {
                // Layout cards show the template's own style if it has one,
                // otherwise the user's colours (the style step comes next).
                var colors = StylePresets.Find(template.StyleId)?.ApplyTo(_current) ?? _current;
                var card = BuildCard(template.NameKey, template.DescriptionKey, template.Featured,
                                     ProfilePreview.Build(LayoutPreview.From(template), colors), template);
                card.MouseLeftButtonUp += (_, _) => SelectTemplate(template);
                card.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2) { SelectTemplate(template); Next(); }
                };
                CardsGrid.Children.Add(card);
            }

            if (_selectedTemplate != null)
                SelectTemplate(_selectedTemplate);
            else
                ApplyButton.IsEnabled = false;
        }

        private void ShowStyleStep()
        {
            _step = Step.Style;
            _cards.Clear();
            CardsGrid.Children.Clear();
            CardsGrid.Columns = 3;

            SetResourceReference(TitleProperty, "Styles_Title");
            HeaderText.SetResourceReference(TextBlock.TextProperty, "Styles_Title");
            SubtitleText.SetResourceReference(TextBlock.TextProperty, "Styles_Subtitle");
            HintText.SetResourceReference(TextBlock.TextProperty, "Styles_Hint");
            ApplyButton.SetResourceReference(ContentProperty, "Styles_Apply");

            // In the full flow the user has already committed to a layout, so
            // "Not now" makes way for "Back"; "Keep current" covers skipping.
            BackButton.Visibility = _stylesOnly ? Visibility.Collapsed : Visibility.Visible;
            SkipButton.Visibility = _stylesOnly ? Visibility.Visible : Visibility.Collapsed;

            var layout = _fixedLayout ?? LayoutPreview.From(_selectedTemplate!);

            if (!_stylesOnly)
            {
                var keep = BuildCard("Styles_KeepCurrent_Name", "Styles_KeepCurrent_Desc", false,
                                     ProfilePreview.Build(layout, _current), KeepCurrentCard);
                keep.MouseLeftButtonUp += (_, _) => SelectStyle(null);
                keep.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2) { SelectStyle(null); Apply(); }
                };
                CardsGrid.Children.Add(keep);
            }

            foreach (var style in StylePresets.All)
            {
                var card = BuildCard(style.NameKey, style.DescriptionKey, style.Featured,
                                     ProfilePreview.Build(layout, style.ApplyTo(_current)), style);
                card.MouseLeftButtonUp += (_, _) => SelectStyle(style);
                card.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2) { SelectStyle(style); Apply(); }
                };
                CardsGrid.Children.Add(card);
            }

            if (_stylesOnly)
            {
                _styleChosen = false;
                ApplyButton.IsEnabled = false;
            }
            else
            {
                // Preselect the template's own style (the anniversary theme),
                // otherwise "Keep current".
                SelectStyle(StylePresets.Find(_selectedTemplate?.StyleId));
            }
        }

        // ---- Cards ----

        private Border BuildCard(string nameKey, string descriptionKey, bool featured, FrameworkElement preview, object key)
        {
            var stack = new StackPanel();
            stack.Children.Add(preview);

            var title = new TextBlock
            {
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 2),
                TextWrapping = TextWrapping.Wrap,
            };
            title.SetResourceReference(TextBlock.TextProperty, nameKey);

            var header = new DockPanel();
            if (featured)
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
            desc.SetResourceReference(TextBlock.TextProperty, descriptionKey);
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

            _cards[key] = card;
            return card;
        }

        // ---- Selection ----

        private void Highlight(object key)
        {
            foreach (var (k, card) in _cards)
            {
                card.SetResourceReference(Border.BorderBrushProperty,
                    ReferenceEquals(k, key) ? "PrimaryHueMidBrush" : "MaterialDesignDivider");
            }
        }

        private void SelectTemplate(PanelTemplate template)
        {
            _selectedTemplate = template;
            Highlight(template);
            ApplyButton.IsEnabled = true;
        }

        private void SelectStyle(StylePreset? style)
        {
            _selectedStyle = style;
            _styleChosen = true;
            Highlight((object?)style ?? KeepCurrentCard);
            ApplyButton.IsEnabled = true;
        }

        // ---- Actions ----

        private void Next()
        {
            if (_selectedTemplate != null)
                ShowStyleStep();
        }

        private void Apply()
        {
            if (!_styleChosen)
                return;

            if (_stylesOnly)
            {
                if (_selectedStyle != null)
                    _onStylePicked?.Invoke(_selectedStyle);
            }
            else if (_selectedTemplate != null)
            {
                _host?.ApplyTemplate(_selectedTemplate, _selectedStyle);
            }
            Close();
        }

        private void Click_Apply(object sender, RoutedEventArgs e)
        {
            if (_step == Step.Layout) Next();
            else Apply();
        }

        private void Click_Back(object sender, RoutedEventArgs e) => ShowLayoutStep();

        private void Click_Skip(object sender, RoutedEventArgs e) => Close();
    }
}
