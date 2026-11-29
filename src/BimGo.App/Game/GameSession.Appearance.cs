using BimGo.Audio;
using BimGo.Platform;
using BimGo.Rendering;
using BimGo.Scene;

// The class belongs to the Game namespace
namespace BimGo.Game
{
    /// <summary>
    /// QOL round: the pause menu's Appearance tab (was Debug): the Colour profiles row opens the COLOUR PROFILES panel,
    /// and the glass keywords for the next Go. Also the options
    /// preview: the scene without the backdrop, only the graphics settings showing.
    /// </summary>
    internal sealed partial class GameSession
    {
        #region Fields

        /// <summary>Longest keyword list typed in the session.</summary>
        private const int MAX_KEYWORD_TEXT = 200;

        // Glass override (per machine, saved with the settings)
        private List<string> _glassKeywords = new();

        // The glass keywords this snapshot was made with (changes show "next Go")
        private string _glassKeywordsAtLoad = string.Empty;

        // Options preview: the scene shows through, only the graphics settings are drawn (Esc returns)
        private bool _menuPreview;

        #endregion

        #region Settings

        /// <summary>
        /// Reads the overrides from the snapshot's settings (constructor).
        /// </summary>
        private void ReadAppearanceSettings(LaunchSettings settings)
        {
            _glassKeywords = MaterialOverrides.CleanKeywords(settings.GlassKeywords);
            _glassKeywordsAtLoad = MaterialOverrides.FormatKeywords(_glassKeywords);
        }

        /// <summary>
        /// Writes the overrides for next time (session end).
        /// </summary>
        private void WriteAppearanceSettings(LaunchSettings settings)
        {
            settings.GlassKeywords = new List<string>(_glassKeywords);
        }

        #endregion

        #region Appearance tab

        /// <summary>
        /// Appearance tab (was Debug): colour profiles, then the material overrides (glass keywords).
        /// </summary>
        private void BuildAppearanceTab(FontAtlas f, InputState input, float ix, float y, float iw)
        {
            // ---- Colour profiles (by value or search set, their own panel)
            if (PageRow(f, input, ix, y, iw, "Colour profiles", ColourProfileSummary()))
            {
                Sound.Play(SoundId.UiClick);
                OpenColourProfiles();
                return;
            }
            y += S(44);

            // ---- Material overrides
            _ui.Text(f.Small, ix, y, "MATERIAL OVERRIDES", UiTheme.TEXT_MUTED, S(1.8f));
            y += S(26);

            // Glass (baked at Go)
            if (KeywordRow(f, input, ix, y, iw, "Glass keywords", _glassKeywords))
            {
                BeginTextEdit("GLASS KEYWORDS (TAKE EFFECT AT THE NEXT GO / EXPORT)", MaterialOverrides.FormatKeywords(_glassKeywords), MAX_KEYWORD_TEXT, text =>
                {
                    _glassKeywords = MaterialOverrides.ParseKeywords(text);
                    if (MaterialOverrides.FormatKeywords(_glassKeywords) != _glassKeywordsAtLoad)
                    {
                        Toast("Glass keywords saved: see-through is baked into the snapshot, so they apply at the next Go / Export.", 5f);
                    }
                });
            }
            y += S(22);
            bool glassPending = MaterialOverrides.FormatKeywords(_glassKeywords) != _glassKeywordsAtLoad;
            _ui.Text(f.Small, ix, y, glassPending ? "Changed: applies at the next Go / Export" : "Applies at Go / Export (baked)",
                glassPending ? UiTheme.MEASURE_LABEL : UiTheme.TEXT_FAINT);
            y += S(30);

            // Polish round P-A1: the window-size check (layouts at 720p / 1080p / 1440p)
            BuildWindowCheckRow(f, input, ix, y, iw);
        }

        /// <summary>
        /// A label with a summary on the right and a chevron; a click opens its page.
        /// </summary>
        /// <returns>True when clicked.</returns>
        private bool PageRow(FontAtlas f, InputState input, float x, float y, float w, string label, ReadOnlySpan<char> summary)
        {
            bool hover = Hover(input, x, y - S(4), w, S(26));
            if (hover) { _ui.Rect(x - S(4), y - S(4), w + S(8), S(26), Rgba.Hex(0xFFFFFF, 0.06f)); }
            _ui.Text(f.Body, x, y, label, hover ? UiTheme.ACCENT : UiTheme.TEXT);
            _ui.TextRight(f.Small, x + w - S(16), y + S(2), summary, Rgba.Hex(0x67E8F9));
            _ui.Text(f.Body, x + w - S(10), y, "›", hover ? UiTheme.ACCENT : UiTheme.TEXT_MUTED);
            if (hover && input.LeftPressed)
            {
                input.ConsumeClicks();
                return true;
            }
            return false;
        }

        /// <summary>
        /// A label with its keyword list (shortened to fit) on the right; a click edits it.
        /// </summary>
        /// <returns>True when clicked.</returns>
        private bool KeywordRow(FontAtlas f, InputState input, float x, float y, float w, string label, List<string> keywords)
        {
            bool hover = Hover(input, x, y - S(3), w, S(24));
            float labelW = _ui.Text(f.Body, x, y, label, hover ? UiTheme.ACCENT : UiTheme.TEXT);
            string value = keywords.Count == 0 ? "none" : MaterialOverrides.FormatKeywords(keywords);
            float room = w - labelW - S(12);
            if (UiBatch.Measure(f.Small, value) > room)
            {
                int n = value.Length;
                while (n > 1 && UiBatch.Measure(f.Small, value.AsSpan(0, n)) + UiBatch.Measure(f.Small, "...") > room) { n--; }
                value = value.Substring(0, n) + "...";
            }
            _ui.TextRight(f.Small, x + w, y + S(2), value, keywords.Count == 0 ? UiTheme.TEXT_FAINT : Rgba.Hex(0x67E8F9));
            if (hover && input.LeftPressed)
            {
                input.ConsumeClicks();
                Sound.Play(SoundId.UiClick);
                return true;
            }
            return false;
        }

        #endregion

        #region Options preview

        /// <summary>
        /// Closes the settings panel and returns to the model.
        /// </summary>
        /// <returns>True when the preview was open.</returns>
        private bool CloseMenuPreview()
        {
            if (!_menuPreview) { return false; }
            _menuPreview = false;
            _activeSlider = -1;
            if (_paused) { SetPaused(false); }
            return true;
        }

        /// <summary>
        /// Settings over the model: the Display / Appearance card.
        /// </summary>
        private void BuildMenuPreview(FontAtlas f, InputState input, int width, int height)
        {
            if (!input.LeftDown) { _activeSlider = -1; }
            // Polish round P-A1: the card's height comes from the window (it scrolls when short), DONE always fits under it
            float columnW = S(280), pad = S(48);
            float x = width - S(56) - columnW;
            float cardTop = pad + S(32), doneReserve = S(12) + S(36);
            float cardH = SettingsCardHeight(cardTop, doneReserve);
            float panelTop = pad - S(36), panelBottom = cardTop + cardH + doneReserve + S(12);
            _ui.Rect(x - S(16), panelTop, columnW + S(32), MathF.Min(panelBottom, height - S(8)) - panelTop, Rgba.Hex(0x101318, 0.55f));

            _ui.Text(f.Small, x, panelTop + S(10), "SETTINGS", UiTheme.ACCENT, S(2f));
            _ui.TextRight(f.Small, x + columnW, panelTop + S(10), "ESC CLOSES", UiTheme.TEXT_MUTED, S(1.2f));
            cardH = BuildSettingsTabs(f, input, x, pad, columnW, doneReserve);

            float doneY = cardTop + cardH + S(12);
            if (MenuButton(f, x, doneY, columnW, "CLOSE SETTINGS", false, false, height: S(36), compact: true)) { CloseMenuPreview(); }
        }

        #endregion
    }
}
