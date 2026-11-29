using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Runtime;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MD = MaterialDesignThemes.Wpf;


namespace ClickyKeys
{
    public interface AppearanceOverlay
    {
        void LoadAppearanceFile(string file);
        void SelectAppearanceFile(string file);
        void RevertAppearanceFile();
    }
    public partial class Appearance : Window, AppearanceOverlay
    {
        private DependencyPropertyDescriptor _colorDp;

        private AppearanceConfiguration _appearance;

        private string _selectedAppearanceProfile;
        private string _temporaryAppearanceProfile = string.Empty;

        // Which profile type the shared "Save As" popup is currently editing.
        private enum SaveAsMode { Appearance, Panels }
        private SaveAsMode _saveAsMode = SaveAsMode.Appearance;

        // Base (no-scrollbar) window width and whether we've currently widened
        // it to make room for the vertical scrollbar. When the scrollbar shows,
        // the window grows by its width so the content keeps the same width.
        private double _baseWidth;
        private bool _widenedForScrollbar;

        private readonly IOverlay _mainOverlay;
        public FontAppearance KeysFontAppearance { get; set; } = new FontAppearance();
        public FontAppearance ValuesFontAppearance { get; set; } = new FontAppearance();

        private Color backgroundColor;
        private Color panelsColor;
        private Color keysColor;
        private Color valuesColor;

        // Suppresses the slider ValueChanged handlers while the window is being
        // populated. InitializeComponent creates the sliders with their XAML
        // default values, which would otherwise fire ValueChanged and overwrite
        // the loaded profile's opacity/rainbow values (and mutate the live
        // window) before SetOnStart can reflect the real values. Starts true so
        // the construction-time events are ignored; SetOnStart clears it once
        // the sliders hold the profile's values.
        private bool _suppressSliderApply = true;

        public Appearance(AppearanceConfiguration appearanceConfiguration, IOverlay mainOverlay, string selectedPrifile)
        {
            _appearance = appearanceConfiguration;
            _mainOverlay = mainOverlay;
        

            InitializeComponent();

            _selectedAppearanceProfile = selectedPrifile;

            DataContext = this;

            _colorDp = DependencyPropertyDescriptor.FromProperty(
            MD.ColorPicker.ColorProperty, typeof(MD.ColorPicker));


            _colorDp.AddValueChanged(BackgroundColorPicker, OnBackgroundColorChanged);

            _colorDp.AddValueChanged(PanelsColorPicker, OnPanelsColorChanged);

            _colorDp.AddValueChanged(KeysColorPicker, OnKeysColorChanged);

            _colorDp.AddValueChanged(ValuesColorPicker, OnValuesColorChanged);

            this.Closed += OnClosedDetachHandlers;

            SetOnStart();
            this.Tag = "idle";

            // Remember the design width so we can widen by exactly the
            // scrollbar's width when it appears (and restore it when it hides).
            _baseWidth = Width;

        }

        private void SetOnStart()
        {
            // Populate controls without letting the slider handlers re-apply /
            // overwrite the profile values; re-enabled at the end.
            _suppressSliderApply = true;

            RowsCount.Value = _appearance.GridRows;
            ColumnsCount.Value = _appearance.GridColumns;
            PanelWidthCount.Value = _appearance.PanelWidth;
            PanelHeightCount.Value = _appearance.PanelHeight;

            BackgroundRainbowCheckBox.IsChecked = _appearance.IsBackgroundRainbow;
            if (_appearance.IsBackgroundRainbow == true)
                _mainOverlay.SetBackgroundRainbow(true);
            else
                _mainOverlay.SetBackgroundRainbow(false);

            RainbowSpeedSlider.Value = Math.Clamp(_appearance.RainbowSpeedSeconds, 1, 10);

            // Reflect the profile's overlay opacity on the slider and apply it
            // live (setting Value raises WindowOpacitySlider_ValueChanged, which
            // pushes it to the overlay window). Clamped to the slider's range.
            WindowOpacitySlider.Value = Math.Clamp(_appearance.WindowOpacity, 20, 100);
            BackgroundOpacitySlider.Value = Math.Clamp(_appearance.BackgroundOpacity, 0, 100);
            PanelOpacitySlider.Value = Math.Clamp(_appearance.PanelOpacity, 0, 100);

            BackgroundColorPicker.Color = (Color)ColorConverter.ConvertFromString(_appearance.BackgroundColor);
            PanelsColorPicker.Color = (Color)ColorConverter.ConvertFromString(_appearance.PanelsColor);
            KeysColorPicker.Color = (Color)ColorConverter.ConvertFromString(_appearance.KeysTextColor);
            ValuesColorPicker.Color = (Color)ColorConverter.ConvertFromString(_appearance.ValuesTextColor);


            KeysFontPicker.AppearanceParameter = _appearance.KeysFontAppearance;
            ValuesFontPicker.AppearanceParameter = _appearance.ValuesFontAppearance;

            UpdateProfileLabels();

            // Controls now mirror the profile; user interaction may apply again.
            _suppressSliderApply = false;
        }

        private static string SettingsDirectory => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClickyKeys", "settings");

        /// <summary>Full path of the style profile currently shown (a profile
        /// picked this session, otherwise the one the window opened with).</summary>
        private string ActiveStyleProfilePath => System.IO.Path.Combine(SettingsDirectory,
            _temporaryAppearanceProfile != string.Empty ? _temporaryAppearanceProfile : _selectedAppearanceProfile);

        private string ActiveLayoutName => ((PanelOverlay)_mainOverlay).ActivePanelsProfileName;

        /// <summary>Header shows both active profiles; each tab shows its own.</summary>
        private void UpdateProfileLabels()
        {
            string style = System.IO.Path.GetFileNameWithoutExtension(ActiveStyleProfilePath);
            string layout = ActiveLayoutName;
            string prefix = LocalizationManager.T("Appearance_Profile");

            ProfilesLabel.Content = $"{layout} · {style}";
            PanelsProfilesLabel.Content = $"{prefix} {layout}";
            StyleProfileLabel.Content = $"{prefix} {style}";
        }

        /// <summary>The grid follows the panels profile, so refresh the grid
        /// fields after a layout was previewed, loaded or reverted.</summary>
        private void RefreshGridControls()
        {
            RowsCount.Value = _appearance.GridRows;
            ColumnsCount.Value = _appearance.GridColumns;
        }

        private void OnBackgroundColorChanged(object sender, EventArgs e)
        {
            var picker = (MD.ColorPicker)sender;
            backgroundColor = picker.Color;
            UpdateHexBox(BackgroundColorHex, backgroundColor);
            WeakReferenceMessenger.Default.Send(
                new ColorChangedMessage(backgroundColor, ColorTarget.Background));
        }

        private void OnPanelsColorChanged(object sender, EventArgs e)
        {
            var picker = (MD.ColorPicker)sender;
            panelsColor = picker.Color;
            UpdateHexBox(PanelsColorHex, panelsColor);
            WeakReferenceMessenger.Default.Send(
                new ColorChangedMessage(panelsColor, ColorTarget.Panels));
        }

        private void OnKeysColorChanged(object sender, EventArgs e)
        {
            var picker = (MD.ColorPicker)sender;
            keysColor = picker.Color;
            UpdateHexBox(KeysColorHex, keysColor);
            WeakReferenceMessenger.Default.Send(
                new ColorChangedMessage(keysColor, ColorTarget.Keys));
        }

        private void OnValuesColorChanged(object sender, EventArgs e)
        {
            var picker = (MD.ColorPicker)sender;
            valuesColor = picker.Color;
            UpdateHexBox(ValuesColorHex, valuesColor);
            WeakReferenceMessenger.Default.Send(
                new ColorChangedMessage(valuesColor, ColorTarget.Values));
        }

        // --------------------------------------------------------------
        // Hex colour text fields
        // --------------------------------------------------------------
        // Each colour has a small text box that mirrors the picker's value as a
        // "#RRGGBB" string and lets the user type a colour code directly. The
        // picker is the single source of truth: editing a box only sets the
        // picker (on Enter / focus loss), and the picker's change handler writes
        // the normalised hex back into the box.

        private bool _suppressPickerFromHex;

        private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>Refreshes a hex box from a colour without re-triggering a parse.</summary>
        private void UpdateHexBox(TextBox? box, Color color)
        {
            if (box is null) return;
            _suppressPickerFromHex = true;
            box.Text = ColorToHex(color);
            _suppressPickerFromHex = false;
        }

        /// <summary>
        /// Parses "#RGB", "#RRGGBB", "#AARRGGBB" (with or without the leading
        /// '#') or a known colour name. Returns false on anything invalid.
        /// </summary>
        private static bool TryParseHexColor(string? input, out Color color)
        {
            color = Colors.Black;
            if (string.IsNullOrWhiteSpace(input)) return false;

            string s = input.Trim();
            if (!s.StartsWith("#") && System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9a-fA-F]+$"))
                s = "#" + s;

            try
            {
                if (ColorConverter.ConvertFromString(s) is Color c)
                {
                    color = c;
                    return true;
                }
            }
            catch
            {
                // Fall through to the invalid result.
            }
            return false;
        }

        /// <summary>Maps a hex text box back to the picker it controls.</summary>
        private MD.ColorPicker? PickerForHexBox(TextBox box) =>
            box == BackgroundColorHex ? BackgroundColorPicker :
            box == PanelsColorHex     ? PanelsColorPicker :
            box == KeysColorHex       ? KeysColorPicker :
            box == ValuesColorHex     ? ValuesColorPicker : null;

        /// <summary>
        /// Applies the typed hex to its picker. Invalid input is reverted to the
        /// picker's current colour so the box never shows a bogus value.
        /// </summary>
        private void CommitHexBox(TextBox box)
        {
            if (_suppressPickerFromHex) return;

            var picker = PickerForHexBox(box);
            if (picker is null) return;

            if (TryParseHexColor(box.Text, out Color parsed))
            {
                if (picker.Color != parsed)
                    picker.Color = parsed; // raises the picker change handler, which re-writes the box
                else
                    UpdateHexBox(box, picker.Color);
            }
            else
            {
                UpdateHexBox(box, picker.Color);
            }
        }

        private void ColorHex_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox box)
            {
                e.Handled = true;
                CommitHexBox(box);
            }
        }

        private void ColorHex_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox box)
                CommitHexBox(box);
        }

        void ForceColorChange()
        {
            OnBackgroundColorChanged(BackgroundColorPicker, EventArgs.Empty);
            OnPanelsColorChanged(PanelsColorPicker, EventArgs.Empty);
            OnKeysColorChanged(KeysColorPicker, EventArgs.Empty);
            OnValuesColorChanged(ValuesColorPicker, EventArgs.Empty);
        }

        private void OnClosedDetachHandlers(object? sender, EventArgs e)
        {
            if (_colorDp is null) return;
            _colorDp.RemoveValueChanged(BackgroundColorPicker, OnBackgroundColorChanged);
            _colorDp.RemoveValueChanged(PanelsColorPicker, OnPanelsColorChanged);
            _colorDp.RemoveValueChanged(KeysColorPicker, OnKeysColorChanged);
            _colorDp.RemoveValueChanged(ValuesColorPicker, OnValuesColorChanged);
            this.Closed -= OnClosedDetachHandlers;
            _colorDp = null!;
        }
        private void Window_Closed(object? sender, EventArgs e)
        {
            _mainOverlay.OnAppearanceClose(_selectedAppearanceProfile);
        }

        private void Click_BackgroundRainbowCheckBox(object? sender, EventArgs e)
        {
            _mainOverlay.SetBackgroundRainbow(BackgroundRainbowCheckBox.IsChecked);
        }

        // Live-updates the rainbow cycle length as the user drags the slider.
        private void RainbowSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderApply) return;
            _mainOverlay?.SetRainbowSpeed((int)RainbowSpeedSlider.Value);
        }

        // Live-updates the overlay window opacity as the user drags the slider,
        // and records it on the active profile so it persists on save.
        private void WindowOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderApply) return;
            int value = (int)WindowOpacitySlider.Value;
            if (_appearance != null)
                _appearance.WindowOpacity = value;
            _mainOverlay?.SetWindowOpacity(value);
        }

        // Live-updates the transparent-mode background opacity and records it on
        // the active profile so it persists on save.
        private void BackgroundOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderApply) return;
            int value = (int)BackgroundOpacitySlider.Value;
            if (_appearance != null)
                _appearance.BackgroundOpacity = value;
            _mainOverlay?.SetBackgroundOpacity(value);
        }

        // Live-updates the panel glass-fill opacity and records it on the active
        // profile so it persists on save.
        private void PanelOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderApply) return;
            int value = (int)PanelOpacitySlider.Value;
            if (_appearance != null)
                _appearance.PanelOpacity = value;
            _mainOverlay?.SetPanelOpacity(value);
        }
        // The grid belongs to the panels profile: saved there immediately,
        // like panel bindings, independent of the Style tab's Save.
        private void Click_GridRows(object? sender, EventArgs e) => ApplyGridFromControls();

        private void Click_GridColumns(object? sender, EventArgs e) => ApplyGridFromControls();

        private void ApplyGridFromControls()
        {
            _mainOverlay.SetPanelsGrid((int)RowsCount.Value, (int)ColumnsCount.Value);
            RefreshGridControls();
        }
        private void Click_PanelWidth(object? sender, EventArgs e)
        {
            _appearance.PanelWidth = (int)PanelWidthCount.Value;
            _mainOverlay.OnGridChange(_appearance);
        }
        private void Click_PanelHeight(object? sender, EventArgs e)
        {
            _appearance.PanelHeight = (int)PanelHeightCount.Value;
            _mainOverlay.OnGridChange(_appearance);
        }
        // Plain "Save": persists the current edits to the active profile
        // (the temporary one if a different profile was selected this session,
        // otherwise the one we opened with) and closes. "Save As" no longer
        // routes through here — it has its own popup (see Click_SaveAsConfirm).
        private async void Click_SaveAndClose(object? sender, EventArgs e)
        {
            if (_temporaryAppearanceProfile != string.Empty)
                _selectedAppearanceProfile = _temporaryAppearanceProfile;

            await SaveProfileAsync(_selectedAppearanceProfile);
        }

        // Writes the current appearance state to <paramref name="profileFile"/>
        // (a "*.json" file name), notifies the main window, and closes. Shared
        // by the plain "Save" and the "Save As" popup so both paths persist an
        // identical snapshot of the UI.
        private async Task SaveProfileAsync(string profileFile)
        {
            _selectedAppearanceProfile = profileFile;

            AppearanceService _appearanceService = new(_selectedAppearanceProfile);
            AppearanceConfiguration _appearanceConfiguration = _appearanceService.Load();

            // Grid rows/columns are not written here: they belong to the
            // panels profile (Layout tab) and are saved there immediately.
            _appearanceConfiguration.PanelWidth = (int)PanelWidthCount.Value;
            _appearanceConfiguration.PanelHeight = (int)PanelHeightCount.Value;
            _appearanceConfiguration.WindowOpacity = (int)WindowOpacitySlider.Value;
            _appearanceConfiguration.BackgroundOpacity = (int)BackgroundOpacitySlider.Value;
            _appearanceConfiguration.PanelOpacity = (int)PanelOpacitySlider.Value;
            var converter = new ColorConverter();
            _appearanceConfiguration.BackgroundColor = converter.ConvertToString(backgroundColor);
            _appearanceConfiguration.PanelsColor = converter.ConvertToString(panelsColor);
            _appearanceConfiguration.KeysTextColor = converter.ConvertToString(keysColor);
            _appearanceConfiguration.ValuesTextColor = converter.ConvertToString(valuesColor);
            _appearanceConfiguration.KeysFontAppearance = KeysFontPicker.AppearanceParameter;
            _appearanceConfiguration.ValuesFontAppearance = ValuesFontPicker.AppearanceParameter;
            _appearanceConfiguration.IsBackgroundRainbow = BackgroundRainbowCheckBox.IsChecked ?? false;
            _appearanceConfiguration.RainbowSpeedSeconds = (int)RainbowSpeedSlider.Value;

            // Async atomic save: doesn't block the UI thread while the file
            // hits disk. If the async path fails for any reason we fall back
            // to the synchronous save so the user's changes still land.
            try
            {
                await _appearanceService.SaveAsync(_appearanceConfiguration);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SaveProfileAsync: SaveAsync failed, falling back: {ex}");
                _appearanceService.Save(_appearanceConfiguration);
            }

            _mainOverlay.OnAppearanceClose(_selectedAppearanceProfile);
            this.Close();
        }
        // Style profile picker. Previewing applies a style live; "Load" makes it
        // the profile the footer's Save writes to; closing otherwise reverts.
        private void Click_Load(object? sender, EventArgs e)
        {
            // Each saved style is drawn on the user's current layout.
            var layout = _mainOverlay is ITemplateHost host
                ? host.CurrentLayout
                : new LayoutPreview(_appearance.GridRows, _appearance.GridColumns, Array.Empty<string>());

            ShowProfileLoader(new ProfileLoader(
                "ProfileLoader_StyleTitle",
                SettingsDirectory,
                ActiveStyleProfilePath,
                buildPreview: path => ProfilePreviewReader.TryReadStyle(path) is { } style
                    ? ProfilePreview.Build(layout, style)
                    : ProfilePreview.BuildUnavailable(),
                preview: LoadAppearanceFile,
                commit: SelectAppearanceFile,
                revert: RevertAppearanceFile));
        }

        // Built-in style gallery, previewed on the current layout. The picked
        // style is written as its own profile and behaves like one picked in
        // the profile loader: shown live, saved by Save, reverted by Exit.
        private void Click_BrowseStyles(object? sender, RoutedEventArgs e)
        {
            if (_mainOverlay is not ITemplateHost host)
                return;

            var gallery = new TemplatesWindow(host.CurrentLayout, _appearance, ApplyStylePreset) { Owner = this };
            gallery.ShowDialog();
        }

        private void ApplyStylePreset(StylePreset style)
        {
            new AppearanceService(style.FileName).Save(style.ApplyTo(_appearance));
            LoadAppearanceFile(style.FileName);
            SelectAppearanceFile(style.FileName);
        }

        // ---- Panels profile (Layout tab) ----

        // Panels profile picker. Loading applies the layout (with its grid)
        // and persists the choice via MainWindow immediately — no Save needed.
        private void Click_LoadPanelsProfile(object? sender, RoutedEventArgs e)
        {
            var panels = (PanelOverlay)_mainOverlay;

            // Each saved layout is drawn in the current style. Legacy layouts
            // without their own grid get the current one, as on load.
            var style = _appearance;
            int rows = _appearance.GridRows, columns = _appearance.GridColumns;

            ShowProfileLoader(new ProfileLoader(
                "ProfileLoader_LayoutTitle",
                PanelsService.PanelsDirectory,
                System.IO.Path.Combine(PanelsService.PanelsDirectory, panels.ActivePanelsProfileName + ".json"),
                buildPreview: path => ProfilePreviewReader.TryReadLayout(path, rows, columns) is { } layout
                    ? ProfilePreview.Build(layout, style)
                    : ProfilePreview.BuildUnavailable(),
                preview: path => { panels.LoadPanelsFile(path); RefreshGridControls(); },
                commit: panels.SelectPanelsFile,
                revert: panels.RevertPanelsFile));
        }

        /// <summary>Opens one picker at a time and refreshes the labels and
        /// grid fields once it closes.</summary>
        private void ShowProfileLoader(ProfileLoader loader)
        {
            if (this.Tag?.ToString() == "loading")
                return;

            loader.Owner = this;
            this.Tag = "loading";
            loader.Closed += (_, __) =>
            {
                this.Tag = "idle";
                RefreshGridControls();
                UpdateProfileLabels();
            };
            loader.Show();
        }

        // Save the CURRENT panel layout as a new named profile, reusing the
        // shared "Save As" popup in panels mode.
        private void Click_SaveAsPanelsProfile(object? sender, RoutedEventArgs e)
        {
            _saveAsMode = SaveAsMode.Panels;
            SaveAsNameTextBox.Text = string.Empty;
            SaveAsErrorText.Visibility = Visibility.Collapsed;
            SaveAsOverlay.Visibility = Visibility.Visible;
            SaveAsNameTextBox.Focus();
        }

        // Fires on any extent/viewport change (expanding a section, switching
        // tab, etc.). When the vertical scrollbar's computed visibility flips,
        // grow/shrink the window by the scrollbar width so the content area
        // width is unchanged. Shared by both tabs' scroll viewers.
        private void ContentScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (sender is not ScrollViewer scroller || !scroller.IsVisible)
                return;

            bool visible =
                scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible;

            if (visible == _widenedForScrollbar)
                return;

            double scrollbarWidth = SystemParameters.VerticalScrollBarWidth;
            Width = visible ? _baseWidth + scrollbarWidth : _baseWidth;
            _widenedForScrollbar = visible;
        }
        private void Click_Close(object? sender, EventArgs e)
        {
            _mainOverlay.OnAppearanceClose(_selectedAppearanceProfile);
            this.Close();
        }

        // "Save As" now opens a small modal popup (SaveAsOverlay) instead of
        // revealing an inline textbox in the footer. Clear any previous input
        // and validation state, show the popup, and focus the name field.
        private void Click_SaveAs(object? sender, EventArgs e)
        {
            _saveAsMode = SaveAsMode.Appearance;
            SaveAsNameTextBox.Text = string.Empty;
            SaveAsErrorText.Visibility = Visibility.Collapsed;
            SaveAsOverlay.Visibility = Visibility.Visible;
            SaveAsNameTextBox.Focus();
        }

        // Confirm: validate the typed name, then save the current appearance to
        // a brand-new "<name>.json" profile and close. An empty/whitespace name
        // is rejected inline (no save, no close) so the user can correct it.
        private async void Click_SaveAsConfirm(object? sender, RoutedEventArgs e)
        {
            string name = (SaveAsNameTextBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                SaveAsErrorText.Visibility = Visibility.Visible;
                SaveAsNameTextBox.Focus();
                return;
            }

            SaveAsOverlay.Visibility = Visibility.Collapsed;

            if (_saveAsMode == SaveAsMode.Panels)
            {
                // Save current panel layout under the new name and make it
                // active immediately; keep the Appearance window open.
                ((PanelOverlay)_mainOverlay).SavePanelsProfileAs(name);
                UpdateProfileLabels();
                return;
            }

            await SaveProfileAsync(name + ".json");
        }

        // Cancel: dismiss the popup and discard the typed name; nothing is
        // saved and the Appearance window stays open.
        private void Click_SaveAsCancel(object? sender, RoutedEventArgs e)
        {
            SaveAsOverlay.Visibility = Visibility.Collapsed;
        }

        // Keyboard shortcuts inside the name field: Enter confirms, Esc cancels.
        private void SaveAsNameTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Click_SaveAsConfirm(sender, e);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Click_SaveAsCancel(sender, e);
            }
        }

        private void Click_KeysSize(object? sender, EventArgs e)
        {

        }

        private void Click_ValuesSize(object? sender, EventArgs e)
        {

        }


        private void Window_Scroll(object sender, System.Windows.Controls.Primitives.ScrollEventArgs e)
        {

        }

        private void BackgroundRainbowCheckBox_Click(object sender, RoutedEventArgs e)
        {

        }

        public void LoadAppearanceFile(string file)
        {
            AppearanceService appearanceService = new AppearanceService(file);
            var loaded = appearanceService.Load();

             CopyAppearance(_appearance, loaded);

            _mainOverlay.OnGridChange(_appearance);

            SetOnStart();
            ForceColorChange();

        }
        public void SelectAppearanceFile(string file)
        {
            // Stored as a bare file name; ActiveStyleProfilePath resolves it.
            _temporaryAppearanceProfile = System.IO.Path.GetFileName(file);

            SetOnStart();

            this.Tag = "idle";

        }
        public void RevertAppearanceFile()
        {
            string profile = _temporaryAppearanceProfile != string.Empty
                ? _temporaryAppearanceProfile
                : _selectedAppearanceProfile;
            AppearanceService appearanceService = new AppearanceService(profile);
            // Copy into the shared instance (MainWindow holds the same object)
            // instead of replacing it, so the layout grid stays in sync.
            CopyAppearance(_appearance, appearanceService.Load());
            _mainOverlay.OnGridChange(_appearance);
            SetOnStart();
            ForceColorChange();
            this.Tag = "idle";
        }

        /// <summary>Copies the STYLE part of a profile. Grid rows/columns are
        /// deliberately left out: they belong to the panels profile.</summary>
        private static void CopyAppearance(AppearanceConfiguration target, AppearanceConfiguration source)
        {
            target.PanelWidth = source.PanelWidth;
            target.PanelHeight = source.PanelHeight;
            target.WindowOpacity = source.WindowOpacity;
            target.BackgroundOpacity = source.BackgroundOpacity;
            target.PanelOpacity = source.PanelOpacity;
            target.BackgroundColor = source.BackgroundColor;
            target.PanelsColor = source.PanelsColor;
            target.KeysTextColor = source.KeysTextColor;
            target.ValuesTextColor = source.ValuesTextColor;
            target.IsBackgroundRainbow = source.IsBackgroundRainbow;
            target.RainbowSpeedSeconds = source.RainbowSpeedSeconds;

            CopyFontAppearance(target.KeysFontAppearance, source.KeysFontAppearance);
            CopyFontAppearance(target.ValuesFontAppearance, source.ValuesFontAppearance);
        }

        private static void CopyFontAppearance(FontAppearance target, FontAppearance source)
        {
            target.FontFamily = source.FontFamily;
            target.FontSize = source.FontSize;
            target.IsBold = source.IsBold;
            target.IsItalic = source.IsItalic;
            target.IsUnderline = source.IsUnderline;
        }
    }
}
