using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace ClickyKeys
{
    /// <summary>
    /// A ready-made starting layout shown in the template gallery
    /// (<see cref="TemplatesWindow"/>). Applying it writes a regular panels
    /// profile (and, for themed templates, a regular appearance profile), so
    /// the result can be edited, saved and reloaded like any other profile.
    /// </summary>
    public sealed class PanelTemplate
    {
        /// <summary>Stable id, also used for the profile file names.</summary>
        public required string Id { get; init; }

        /// <summary>Localized resource key of the display name.</summary>
        public required string NameKey { get; init; }

        /// <summary>Localized resource key of the one-line description.</summary>
        public required string DescriptionKey { get; init; }

        public required int Rows { get; init; }
        public required int Columns { get; init; }

        /// <summary>Bound inputs in grid order (row by row). Must not exceed
        /// <see cref="Rows"/> × <see cref="Columns"/>.</summary>
        public required IReadOnlyList<PanelsSettings> Panels { get; init; }

        /// <summary>Optional colour theme. Null = keep the user's current
        /// appearance and only change the grid.</summary>
        public AppearanceConfiguration? Theme { get; init; }

        /// <summary>Highlighted in the gallery (e.g. the anniversary theme).</summary>
        public bool Featured { get; init; }

        /// <summary>File name of the panels profile this template writes.</summary>
        public string PanelsFileName => $"Template - {Id}.json";

        /// <summary>File name of the appearance profile a themed template writes.</summary>
        public string ThemeFileName => $"Template - {Id}.json";

        /// <summary>
        /// Builds a full <see cref="PanelState"/> padded to
        /// <see cref="PanelTemplates.PanelSlots"/> entries, the shape every
        /// panels profile on disk has (SetGrid indexes into it by panel id).
        /// </summary>
        public PanelState BuildPanelState()
        {
            var state = new PanelState
            {
                Version = BuildInfo.Version,
                GridRows = Rows,
                GridColumns = Columns,
            };
            for (int i = 0; i < PanelTemplates.PanelSlots; i++)
            {
                if (i < Panels.Count)
                {
                    var p = Panels[i];
                    state.Panels.Add(new PanelsSettings
                    {
                        Index = i,
                        Input = p.Input,
                        KeyCode = p.KeyCode,
                        GamepadButton = p.GamepadButton,
                        Description = p.Description,
                    });
                }
                else
                {
                    state.Panels.Add(new PanelsSettings
                    {
                        Index = i,
                        Input = InputType.None,
                        KeyCode = Key.None,
                        Description = "",
                    });
                }
            }
            return state;
        }
    }

    /// <summary>
    /// Built-in template catalogue. Telemetry showed most users never leave
    /// the default 2×4 WASD layout and a third never count a single input, so
    /// new users get these as a one-click starting point on first launch.
    /// </summary>
    public static class PanelTemplates
    {
        /// <summary>Number of panel slots stored in every panels profile.</summary>
        public const int PanelSlots = 100;

        private static PanelsSettings K(Key key, string label) =>
            new() { Input = InputType.Key, KeyCode = key, Description = label };

        private static PanelsSettings M(InputType input, string label) =>
            new() { Input = input, KeyCode = Key.None, Description = label };

        private static PanelsSettings G(int code, string label) =>
            new() { Input = InputType.Gamepad, KeyCode = Key.None, GamepadButton = code, Description = label };

        /// <summary>The one-year anniversary colour theme (gold on deep navy).</summary>
        private static AppearanceConfiguration AnniversaryTheme() => new()
        {
            Version = BuildInfo.Version,
            GridRows = 2,
            GridColumns = 4,
            BackgroundColor = "#FF1B1933",
            PanelsColor = "#FF2E2A57",
            KeysTextColor = "#FFFFC94D",
            ValuesTextColor = "#FFFFF4D6",
            PanelOpacity = 90,
        };

        public static IReadOnlyList<PanelTemplate> All { get; } =
        [
            new PanelTemplate
            {
                Id = "Anniversary",
                NameKey = "Templates_Anniversary_Name",
                DescriptionKey = "Templates_Anniversary_Desc",
                Rows = 2, Columns = 4,
                Featured = true,
                Theme = AnniversaryTheme(),
                Panels =
                [
                    K(Key.W, "W"), K(Key.A, "A"), K(Key.S, "S"), K(Key.D, "D"),
                    K(Key.Space, "Space"), K(Key.LeftShift, "Shift"),
                    M(InputType.MouseLeft, "LMB"), M(InputType.MouseRight, "RMB"),
                ],
            },
            new PanelTemplate
            {
                Id = "Shooter",
                NameKey = "Templates_Shooter_Name",
                DescriptionKey = "Templates_Shooter_Desc",
                Rows = 2, Columns = 4,
                Panels =
                [
                    K(Key.W, "W"), K(Key.A, "A"), K(Key.S, "S"), K(Key.D, "D"),
                    K(Key.Space, "Jump"), K(Key.R, "Reload"),
                    M(InputType.MouseLeft, "Shoot"), M(InputType.MouseRight, "Aim"),
                ],
            },
            new PanelTemplate
            {
                Id = "MOBA",
                NameKey = "Templates_Moba_Name",
                DescriptionKey = "Templates_Moba_Desc",
                Rows = 2, Columns = 4,
                Panels =
                [
                    K(Key.Q, "Q"), K(Key.W, "W"), K(Key.E, "E"), K(Key.R, "R"),
                    K(Key.D, "D"), K(Key.F, "F"),
                    M(InputType.MouseLeft, "LMB"), M(InputType.MouseRight, "RMB"),
                ],
            },
            new PanelTemplate
            {
                Id = "Rhythm",
                NameKey = "Templates_Rhythm_Name",
                DescriptionKey = "Templates_Rhythm_Desc",
                Rows = 1, Columns = 4,
                Panels =
                [
                    K(Key.D, "D"), K(Key.F, "F"), K(Key.J, "J"), K(Key.K, "K"),
                ],
            },
            new PanelTemplate
            {
                Id = "Mouse",
                NameKey = "Templates_Mouse_Name",
                DescriptionKey = "Templates_Mouse_Desc",
                Rows = 1, Columns = 5,
                Panels =
                [
                    M(InputType.MouseLeft, "LMB"), M(InputType.MouseRight, "RMB"),
                    M(InputType.MouseMiddle, "MMB"),
                    M(InputType.MouseWheelUp, "Wheel ▲"), M(InputType.MouseWheelDown, "Wheel ▼"),
                ],
            },
            new PanelTemplate
            {
                Id = "Gamepad",
                NameKey = "Templates_Gamepad_Name",
                DescriptionKey = "Templates_Gamepad_Desc",
                Rows = 2, Columns = 4,
                Panels =
                [
                    G(GamepadInputService.CodeA, "A"), G(GamepadInputService.CodeB, "B"),
                    G(GamepadInputService.CodeX, "X"), G(GamepadInputService.CodeY, "Y"),
                    G(GamepadInputService.CodeLB, "LB"), G(GamepadInputService.CodeRB, "RB"),
                    G(GamepadInputService.CodeLT, "LT"), G(GamepadInputService.CodeRT, "RT"),
                ],
            },
            new PanelTemplate
            {
                Id = "Classic",
                NameKey = "Templates_Classic_Name",
                DescriptionKey = "Templates_Classic_Desc",
                Rows = 2, Columns = 4,
                Panels =
                [
                    K(Key.W, "W"), K(Key.S, "S"), K(Key.A, "A"), K(Key.D, "D"),
                ],
            },
        ];

        /// <summary>Self-check used by tests: every template fits its grid and
        /// binds no input twice.</summary>
        public static IEnumerable<string> Validate()
        {
            foreach (var t in All)
            {
                if (t.Panels.Count > t.Rows * t.Columns)
                    yield return $"{t.Id}: {t.Panels.Count} panels do not fit {t.Rows}x{t.Columns}";

                var keys = t.Panels.Select(p => p.Input switch
                {
                    InputType.Key => $"key:{p.KeyCode}",
                    InputType.Gamepad => $"pad:{p.GamepadButton}",
                    _ => $"in:{p.Input}",
                }).ToList();
                if (keys.Distinct().Count() != keys.Count)
                    yield return $"{t.Id}: duplicate input binding";
            }
        }
    }
}
