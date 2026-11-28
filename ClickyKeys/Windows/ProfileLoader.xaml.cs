using System;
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
    /// styles), replacing the former near-identical SetLoader / PanelLoader.
    /// Clicking a profile previews it live; "Load" commits it; closing any
    /// other way reverts to the profile that was active before. The active
    /// profile is marked and cannot be deleted from here.
    /// </summary>
    public partial class ProfileLoader : Window
    {
        private readonly Action<string> _preview;
        private readonly Action<string> _commit;
        private readonly Action _revert;
        private readonly string _activeFullPath;

        private string _previewed = string.Empty;
        private bool _committed;

        private Button? _armedDeleteButton;
        private TextBlock? _armedConfirmLabel;

        /// <param name="titleKey">Localized resource key for the window title.</param>
        /// <param name="directory">Folder whose *.json files are the profiles.</param>
        /// <param name="activeFullPath">Full path of the currently active profile.</param>
        /// <param name="preview">Apply a profile live without committing it.</param>
        /// <param name="commit">Make a profile the active one.</param>
        /// <param name="revert">Restore the active profile after a preview.</param>
        public ProfileLoader(string titleKey, string directory, string activeFullPath,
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

            FilesList.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FilesList.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Directory.CreateDirectory(directory);
            var files = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.CurrentCultureIgnoreCase);

            int row = 0;
            foreach (var file in files)
            {
                var confirmLabel = CreateConfirmLabel();
                FilesList.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(confirmLabel, row);
                Grid.SetColumnSpan(confirmLabel, 2);
                FilesList.Children.Add(confirmLabel);
                row++;

                FilesList.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool isActive = IsSamePath(file, _activeFullPath);
                var fileButton = AddFileButton(row, file, isActive);
                if (!isActive)
                    AddDeleteButton(row, file, fileButton, confirmLabel);
                row++;
            }

            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        private static bool IsSamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private Button AddFileButton(int row, string fullPath, bool isActive)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = Path.GetFileNameWithoutExtension(fullPath),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = isActive ? 170 : 230,
            });
            if (isActive)
            {
                var badge = new TextBlock { Margin = new Thickness(6, 0, 0, 0), FontStyle = FontStyles.Italic };
                badge.SetResourceReference(TextBlock.TextProperty, "ProfileLoader_Active");
                content.Children.Add(badge);
            }

            var btn = new Button
            {
                Content = content,
                Height = 40,
                Margin = new Thickness(0, 5, 5, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Style = (Style)FindResource("MaterialDesignOutlinedButton"),
                ToolTip = Path.GetFileNameWithoutExtension(fullPath),
            };
            btn.Click += (_, _) =>
            {
                _previewed = fullPath;
                _preview(fullPath);
            };

            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, 0);
            FilesList.Children.Add(btn);
            return btn;
        }

        private static TextBlock CreateConfirmLabel()
        {
            var label = new TextBlock
            {
                Visibility = Visibility.Collapsed,
                Foreground = new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            };
            label.SetResourceReference(TextBlock.TextProperty, "SetLoader_ConfirmDelete");
            return label;
        }

        /// <summary>Borderless icon button: the X/Y image is the background.</summary>
        private static ImageBrush MakeIconBrush(string fileName) =>
            new(new BitmapImage(new Uri($"pack://application:,,,/Resources/{fileName}")))
            {
                Stretch = Stretch.Uniform
            };

        private void AddDeleteButton(int row, string fullPath, Button fileButton, TextBlock confirmLabel)
        {
            var btn = new Button
            {
                Width = 30,
                Height = 30,
                Tag = "delete",
                Margin = new Thickness(5, 5, 0, 5),
                Background = MakeIconBrush("X_button.png"),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            btn.Click += (_, _) => DeleteClicked(fullPath, btn, fileButton, confirmLabel);

            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, 1);
            FilesList.Children.Add(btn);
        }

        /// <summary>First click arms (green Y icon + warning), second deletes.</summary>
        private void DeleteClicked(string fullPath, Button btn, Button fileButton, TextBlock confirmLabel)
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

            btn.Visibility = Visibility.Collapsed;
            fileButton.Visibility = Visibility.Collapsed;
            confirmLabel.Visibility = Visibility.Collapsed;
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

        private void Click_Load(object sender, RoutedEventArgs e)
        {
            // Nothing previewed → keep the current profile.
            if (!string.IsNullOrEmpty(_previewed))
            {
                _commit(_previewed);
                _committed = true;
            }
            Close();
        }

        private void Click_Exit(object sender, RoutedEventArgs e) => Close();

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            // Closed without committing a preview → restore the active profile.
            if (!_committed && !string.IsNullOrEmpty(_previewed))
                _revert();
        }
    }
}
