using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClickyKeys
{
    /// <summary>
    /// Callbacks a panels-profile picker uses to apply its selection.
    /// Implemented by MainWindow, where the live panel state and counter live.
    /// </summary>
    public interface PanelOverlay
    {
        /// <summary>Preview a profile: load it and apply it live.</summary>
        void LoadPanelsFile(string fullPath);

        /// <summary>Commit a profile as the active one (persists the choice).</summary>
        void SelectPanelsFile(string fullPath);

        /// <summary>Cancel: restore the previously committed active profile.</summary>
        void RevertPanelsFile();

        /// <summary>Save the current panel layout as a new named profile and
        /// make it active.</summary>
        void SavePanelsProfileAs(string name);

        /// <summary>Display name (no extension) of the active panels profile.</summary>
        string ActivePanelsProfileName { get; }
    }

    /// <summary>
    /// One picker for both profile kinds (panels layouts and appearance
    /// styles). Every saved profile is a card with a miniature preview, drawn
    /// by the caller (a style on the current layout, a layout in the current
    /// style). Clicking a card also previews the profile live in the main
    /// window; "Load" commits it; closing any other way reverts to the profile
    /// that was active before. The active profile is marked and cannot be
    /// deleted from here.
    /// </summary>
    public partial class ProfileLoader : Window
    {
        private readonly Action<string> _preview;
        private readonly Action<string> _commit;
        private readonly Action _revert;
        private readonly string _activeFullPath;

        private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);

        private string _previewed = string.Empty;
        private bool _committed;

        private Button? _armedDeleteButton;
        private FrameworkElement? _armedConfirmLabel;

        /// <param name="titleKey">Localized resource key for the window title.</param>
        /// <param name="directory">Folder whose *.json files are the profiles.</param>
        /// <param name="activeFullPath">Full path of the currently active profile.</param>
        /// <param name="buildPreview">Draws the miniature for a profile file
        /// (see <see cref="ProfilePreview"/>); called once per file.</param>
        /// <param name="preview">Apply a profile live without committing it.</param>
        /// <param name="commit">Make a profile the active one.</param>
        /// <param name="revert">Restore the active profile after a preview.</param>
        public ProfileLoader(string titleKey, string directory, string activeFullPath,
            Func<string, FrameworkElement> buildPreview,
            Action<string> preview, Action<string> commit, Action revert)
        {
            _preview = preview;
            _commit = commit;
            _revert = revert;
            _activeFullPath = activeFullPath;

            InitializeComponent();

            TitleText.SetResourceReference(TextBlock.TextProperty, titleKey);
            SetResourceReference(TitleProperty, titleKey);

            PreviewMouseDown += Window_PreviewMouseDown;

            Directory.CreateDirectory(directory);
            var files = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.CurrentCultureIgnoreCase);

            foreach (var file in files)
            {
                FrameworkElement thumbnail;
                try { thumbnail = buildPreview(file); }
                catch (Exception ex)
                {
                    // A preview must never keep the picker from opening.
                    Debug.WriteLine($"ProfileLoader preview failed for {file}: {ex}");
                    thumbnail = ProfilePreview.BuildUnavailable();
                }
                CardsGrid.Children.Add(BuildCard(file, thumbnail, IsSamePath(file, _activeFullPath)));
            }

            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        private static bool IsSamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // ---- Cards ----

        private Border BuildCard(string fullPath, FrameworkElement thumbnail, bool isActive)
        {
            string name = Path.GetFileNameWithoutExtension(fullPath);

            var title = new TextBlock
            {
                Text = name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = name,
            };

            var header = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
            FrameworkElement? confirmLabel = null;
            if (isActive)
            {
                var badge = new TextBlock
                {
                    Margin = new Thickness(6, 0, 0, 0),
                    FontStyle = FontStyles.Italic,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                badge.SetResourceReference(TextBlock.TextProperty, "ProfileLoader_Active");
                badge.SetResourceReference(TextBlock.ForegroundProperty, "MaterialDesignBodyLight");
                DockPanel.SetDock(badge, Dock.Right);
                header.Children.Add(badge);
            }
            else
            {
                confirmLabel = CreateConfirmLabel();
                var delete = CreateDeleteButton();
                DockPanel.SetDock(delete, Dock.Right);
                header.Children.Add(delete);
                delete.Click += (_, _) => DeleteClicked(fullPath, delete, confirmLabel);
            }
            header.Children.Add(title);

            // The delete confirmation is laid over the bottom of the preview
            // rather than added as a row: a taller card would make every row
            // of the UniformGrid taller and push the cards below it down.
            var preview = new Grid();
            preview.Children.Add(thumbnail);
            if (confirmLabel != null)
                preview.Children.Add(confirmLabel);

            var stack = new StackPanel();
            stack.Children.Add(preview);
            stack.Children.Add(header);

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

            card.MouseLeftButtonUp += (_, e) =>
            {
                if (IsDeleteControl(e.OriginalSource))
                    return;
                PreviewProfile(fullPath);
            };
            card.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2 && !IsDeleteControl(e.OriginalSource))
                {
                    PreviewProfile(fullPath);
                    Load();
                }
            };

            _cards[fullPath] = card;
            return card;
        }

        private bool IsDeleteControl(object? source)
        {
            var node = source as DependencyObject;
            while (node != null)
            {
                if (node is Button b && b.Tag is "delete" or "confirm")
                    return true;
                node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
            }
            return false;
        }

        private void PreviewProfile(string fullPath)
        {
            _previewed = fullPath;
            foreach (var (path, card) in _cards)
            {
                card.SetResourceReference(Border.BorderBrushProperty,
                    IsSamePath(path, fullPath) ? "PrimaryHueMidBrush" : "MaterialDesignDivider");
            }
            _preview(fullPath);
        }

        /// <summary>Red banner shown over the bottom of the preview while a
        /// deletion is armed; takes no layout space of its own.</summary>
        private static FrameworkElement CreateConfirmLabel()
        {
            var text = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
            };
            text.SetResourceReference(TextBlock.TextProperty, "SetLoader_ConfirmDelete");

            return new Border
            {
                Visibility = Visibility.Collapsed,
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xD3, 0x2F, 0x2F)),
                CornerRadius = new CornerRadius(0, 0, 6, 6),
                Padding = new Thickness(8, 5, 8, 5),
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Child = text,
            };
        }

        /// <summary>Borderless icon button: the X/Y image is the background.</summary>
        private static ImageBrush MakeIconBrush(string fileName) =>
            new(new BitmapImage(new Uri($"pack://application:,,,/Resources/{fileName}")))
            {
                Stretch = Stretch.Uniform
            };

        private static Button CreateDeleteButton() => new()
        {
            Width = 24,
            Height = 24,
            Tag = "delete",
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(0),
            Background = MakeIconBrush("X_button.png"),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.Transparent,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };

        /// <summary>First click arms (green Y icon + warning), second deletes.</summary>
        private void DeleteClicked(string fullPath, Button btn, FrameworkElement confirmLabel)
        {
            if (btn.Tag as string == "delete")
            {
                btn.Background = MakeIconBrush("Y_button.png");
                btn.Tag = "confirm";
                confirmLabel.Visibility = Visibility.Visible;
                _armedDeleteButton = btn;
                _armedConfirmLabel = confirmLabel;
                return;
            }

            if (_cards.Remove(fullPath, out var card))
                card.Visibility = Visibility.Collapsed;
            _armedDeleteButton = null;
            _armedConfirmLabel = null;

            // Deleting the profile being previewed: go back to the active one.
            if (IsSamePath(fullPath, _previewed))
            {
                _previewed = string.Empty;
                _revert();
            }

            try { File.Delete(fullPath); }
            catch (Exception ex) { Debug.WriteLine($"ProfileLoader delete failed: {ex}"); }
        }

        /// <summary>Clicking anywhere except the armed button cancels the deletion.</summary>
        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_armedDeleteButton == null || IsWithin(e.OriginalSource, _armedDeleteButton))
                return;

            _armedDeleteButton.Background = MakeIconBrush("X_button.png");
            _armedDeleteButton.Tag = "delete";
            if (_armedConfirmLabel != null)
                _armedConfirmLabel.Visibility = Visibility.Collapsed;
            _armedDeleteButton = null;
            _armedConfirmLabel = null;
        }

        private static bool IsWithin(object? source, DependencyObject target)
        {
            var node = source as DependencyObject;
            while (node != null)
            {
                if (ReferenceEquals(node, target))
                    return true;
                DependencyObject? parent = null;
                if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
                    parent = VisualTreeHelper.GetParent(node);
                node = parent ?? LogicalTreeHelper.GetParent(node);
            }
            return false;
        }

        // ---- Footer ----

        private void Load()
        {
            // Nothing previewed → keep the current profile.
            if (!string.IsNullOrEmpty(_previewed))
            {
                _commit(_previewed);
                _committed = true;
            }
            Close();
        }

        private void Click_Load(object sender, RoutedEventArgs e) => Load();

        private void Click_Exit(object sender, RoutedEventArgs e) => Close();

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            // Closed without committing a preview → restore the active profile.
            if (!_committed && !string.IsNullOrEmpty(_previewed))
                _revert();
        }
    }
}
