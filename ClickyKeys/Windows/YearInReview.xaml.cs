using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClickyKeys
{
    /// <summary>
    /// "Your year with ClickyKeys" — a shareable card built from the local
    /// statistics, for the first-anniversary release. Can be saved as a PNG or
    /// copied to the clipboard. Nothing is uploaded: the image goes only where
    /// the user saves or pastes it, and the top-keys list can be left off.
    /// </summary>
    public partial class YearInReview : Window
    {
        private static readonly Brush Gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x4D));
        private static readonly Brush Cream = new SolidColorBrush(Color.FromRgb(0xFF, 0xF4, 0xD6));
        private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0xB7, 0xB1, 0xD6));
        private static readonly Brush Tile = new SolidColorBrush(Color.FromRgb(0x2E, 0x2A, 0x57));
        private static readonly Brush Navy = new SolidColorBrush(Color.FromRgb(0x1B, 0x19, 0x33));

        public YearInReview(YearSummary summary)
        {
            InitializeComponent();
            Render(summary);
            WindowPlacement.CenterOverOwnerWhenSettled(this);
        }

        private static string N(long v) => v.ToString("N0", CultureInfo.CurrentCulture);

        private void Render(YearSummary s)
        {
            SinceText.Text = LocalizationManager.Format("Year_Since",
                s.SinceUtc.ToLocalTime().ToString("d", CultureInfo.CurrentCulture), N(s.DaysWithApp));

            TotalText.Text = N(s.TotalInputs);
            KeysText.Text = N(s.KeyPresses);
            ClicksText.Text = N(s.MouseClicks);
            WheelText.Text = N(s.WheelTicks);
            PadText.Text = N(s.GamepadPresses);

            UptimeValueText.Text = s.Uptime.TotalHours >= 1
                ? LocalizationManager.Format("Year_Hours", N((long)s.Uptime.TotalHours))
                : LocalizationManager.Format("Year_Minutes", N((long)s.Uptime.TotalMinutes));
            PaceText.Text = s.InputsPerHour is { } pace ? N((long)Math.Round(pace)) : "—";

            RenderTopKeys(s);
            RenderBadges(s);

            bool collecting = App.KeyStats?.IsCollecting ?? ConfigStore.Load().CollectKeyStats;
            if (!collecting)
            {
                CollectionOffNote.Text = LocalizationManager.T("Year_CollectionOff");
                CollectionOffNote.Visibility = Visibility.Visible;
            }
        }

        private void RenderTopKeys(YearSummary s)
        {
            TopKeysPanel.Children.Clear();
            if (s.TopKeys.Count == 0)
            {
                TopKeysSection.Visibility = Visibility.Collapsed;
                ShowTopKeysCheckBox.IsEnabled = false;
                return;
            }

            long max = s.TopKeys.Max(k => k.Count);
            // Rows share the count column's width so every bar track is equally long.
            Grid.SetIsSharedSizeScope(TopKeysPanel, true);
            int rank = 1;
            foreach (var key in s.TopKeys)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "Count" });

                var rankText = new TextBlock { Text = $"{rank}.", Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock
                {
                    Text = key.Name, Foreground = Cream, FontSize = 14, FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                };
                var track = new Border { Background = Tile, CornerRadius = new CornerRadius(4), Height = 10, Margin = new Thickness(8, 0, 10, 0) };
                var bar = new Border
                {
                    Background = Gold, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left,
                };
                double fraction = max > 0 ? (double)key.Count / max : 0;
                // Size the bar once the track knows its width.
                track.SizeChanged += (_, e) => bar.Width = Math.Max(6, e.NewSize.Width * fraction);
                track.Child = bar;
                var count = new TextBlock { Text = N(key.Count), Foreground = Cream, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };

                Grid.SetColumn(rankText, 0);
                Grid.SetColumn(name, 1);
                Grid.SetColumn(track, 2);
                Grid.SetColumn(count, 3);
                row.Children.Add(rankText);
                row.Children.Add(name);
                row.Children.Add(track);
                row.Children.Add(count);
                TopKeysPanel.Children.Add(row);
                rank++;
            }
        }

        private void RenderBadges(YearSummary s)
        {
            var statuses = Milestones.Evaluate(s);
            var unlocked = statuses.Where(x => x.Unlocked).ToList();

            BadgesTitle.Text = LocalizationManager.Format("Year_Badges", unlocked.Count, statuses.Count);
            BadgesPanel.Children.Clear();

            if (unlocked.Count == 0)
            {
                BadgesSection.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (var status in unlocked)
                BadgesPanel.Children.Add(MilestoneBadge.Create(status, Gold, Navy, Cream, compact: true));
        }

        private void ShowTopKeys_Click(object sender, RoutedEventArgs e)
        {
            TopKeysSection.Visibility = ShowTopKeysCheckBox.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        /// <summary>Renders the card at 2× for a crisp image.</summary>
        private BitmapSource RenderCard()
        {
            Card.UpdateLayout();
            const double scale = 2.0;
            int w = (int)Math.Ceiling(Card.ActualWidth * scale);
            int h = (int)Math.Ceiling(Card.ActualHeight * scale);

            var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            // Render through a VisualBrush so the card's position inside the
            // window doesn't offset the image.
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(new VisualBrush(Card), null, new Rect(0, 0, Card.ActualWidth, Card.ActualHeight));
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        private void Click_SaveImage(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = LocalizationManager.T("Year_FileName") + ".png",
                DefaultExt = ".png",
                Filter = "PNG (*.png)|*.png",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(RenderCard()));
                using var stream = File.Create(dialog.FileName);
                encoder.Save(stream);
                StatusText.Text = LocalizationManager.Format("Year_Saved", Path.GetFileName(dialog.FileName));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"YearInReview save failed: {ex}");
                StatusText.Text = LocalizationManager.T("Year_SaveFailed");
            }
        }

        private void Click_CopyImage(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetImage(RenderCard());
                StatusText.Text = LocalizationManager.T("Year_Copied");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"YearInReview copy failed: {ex}");
                StatusText.Text = LocalizationManager.T("Year_SaveFailed");
            }
        }

        private void Click_Close(object sender, RoutedEventArgs e) => Close();
    }

    /// <summary>Round badge visual shared by the year card and the Stats window.</summary>
    public static class MilestoneBadge
    {
        public static FrameworkElement Create(MilestoneStatus status, Brush accent, Brush onAccent, Brush text,
            bool compact, bool isNew = false)
        {
            bool unlocked = status.Unlocked;
            var circle = new Border
            {
                Width = compact ? 44 : 48,
                Height = compact ? 44 : 48,
                CornerRadius = new CornerRadius(24),
                Background = unlocked ? accent : Brushes.Transparent,
                BorderBrush = accent,
                BorderThickness = new Thickness(unlocked ? 0 : 2),
                Opacity = unlocked ? 1 : 0.45,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = status.Milestone.Glyph,
                    FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI Emoji"),
                    FontSize = compact ? 20 : 22,
                    Foreground = unlocked ? onAccent : accent,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };

            var name = new TextBlock
            {
                Text = LocalizationManager.T(status.Milestone.NameKey),
                Foreground = text,
                FontSize = 11,
                FontWeight = unlocked ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Opacity = unlocked ? 1 : 0.7,
            };

            var stack = new StackPanel { Width = compact ? 80 : 96, Margin = new Thickness(0, 0, 6, 8) };

            if (isNew)
            {
                var grid = new Grid();
                grid.Children.Add(circle);
                grid.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xF4, 0x43, 0x36)),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4, 0, 4, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -2, 8, 0),
                    Child = new TextBlock
                    {
                        Text = LocalizationManager.T("Milestone_New"),
                        FontSize = 9, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                    },
                });
                stack.Children.Add(grid);
            }
            else
            {
                stack.Children.Add(circle);
            }
            stack.Children.Add(name);

            if (!compact)
            {
                string desc = LocalizationManager.Format(status.Milestone.DescriptionKey,
                    status.Milestone.Format(status.Milestone.Target));
                string progress = unlocked
                    ? desc
                    : $"{desc}\n{status.Milestone.Format(status.Value)} / {status.Milestone.Format(status.Milestone.Target)}";
                stack.ToolTip = progress;

                if (!unlocked)
                {
                    stack.Children.Add(new ProgressBar
                    {
                        Value = status.Progress * 100,
                        Maximum = 100,
                        Height = 4,
                        Margin = new Thickness(10, 4, 10, 0),
                    });
                }
            }

            return stack;
        }
    }
}
