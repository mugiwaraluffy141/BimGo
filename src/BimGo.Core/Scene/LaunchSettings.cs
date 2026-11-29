using System.Text.Json;
using System.Text.Json.Serialization;

// The class belongs to the Scene namespace
namespace BimGo.Scene
{
    /// <summary>
    /// What to do with an element whose triangle count exceeds the threshold.
    /// </summary>
    public enum OverLimitMode
    {
        /// <summary>Replace the element with its bounding box.</summary>
        Proxy = 0,

        /// <summary>Leave the element out.</summary>
        Skip = 1
    }

    /// <summary>
    /// How geometry is coloured.
    /// </summary>
    public enum ColourMode
    {
        /// <summary>Greyscale study-model look.</summary>
        Whitecard = 0,

        /// <summary>Material colours cached from Revit (the shading colour, as Revit's Shaded view).</summary>
        Material = 1,

        /// <summary>
        /// Render colours and textures from the appearance assets (as Revit's Realistic view). Needs a snapshot taken
        /// with <see cref="LaunchSettings.ExtractTextures"/>; without one the walkthrough shows material colours.
        /// </summary>
        Realistic = 2
    }

    /// <summary>
    /// How Revit's tint is drawn in the Realistic colour mode (<see cref="LaunchSettings.RevitTint"/>).
    /// </summary>
    public enum TintMode
    {
        /// <summary>Revit tint ignored.</summary>
        Off = 0,

        /// <summary>The image (and, for an appearance tint, the colour) multiplied by the tint colour in linear light:
        /// Revit's own blend (confirmed against Realistic view on a tint test model).</summary>
        Multiply = 1,

        /// <summary>Build B trial value (hue at the image's lightness), dropped once Multiply was confirmed: read as
        /// <see cref="Multiply"/> (kept so a settings file that has it still reads).</summary>
        KeepLightness = 2
    }

    /// <summary>
    /// Options chosen in the launch dialog. Persisted as JSON in %AppData%\BimGo\settings.json and
    /// shared by the Revit add-in (extraction options) and the standalone app (display options).
    /// </summary>
    public sealed class LaunchSettings
    {
        /// <summary>Keys of the enabled category definitions.</summary>
        public List<string> EnabledCategories { get; set; } = Scene.CategoryCatalog.DefaultEnabledKeys();

        /// <summary>
        /// Extract only what the active view shows (off by default): every model element visible in the view comes in,
        /// whatever its category tick, phase or design option; ticked links contribute what the view shows of them.
        /// </summary>
        public bool ActiveViewOnly { get; set; }

        /// <summary>
        /// Leave out helper geometry: the Light Source subcategory (IES / photometric cones) and any subcategory whose
        /// name contains one of <see cref="HelperSubcategoryKeywords"/> (clearance zones, spray cones…). On by default.
        /// </summary>
        public bool SkipHelperGeometry { get; set; } = true;

        /// <summary>Subcategory name fragments (case-insensitive) treated as helper geometry.</summary>
        public List<string> HelperSubcategoryKeywords { get; set; } = DefaultHelperKeywords();

        /// <summary>The default helper subcategory keywords.</summary>
        public static List<string> DefaultHelperKeywords() => new() { "light source", "clearance", "zone", "cone", "photometric" };

        /// <summary>Triangle threshold per element (FFE and Services only).</summary>
        public int TriangleThreshold { get; set; } = 20000;

        /// <summary>Fallback for elements over the threshold.</summary>
        public OverLimitMode OverLimit { get; set; } = OverLimitMode.Proxy;

        /// <summary>Colour mode at launch.</summary>
        public ColourMode Colour { get; set; } = ColourMode.Whitecard;

        /// <summary>
        /// Extract materials and textures at Go / Export (off by default: the model stays light). Embeds each
        /// material's colour texture (size-capped by <see cref="TextureMaxSize"/>) and per-vertex surface coordinates,
        /// for the Realistic colour mode.
        /// </summary>
        public bool ExtractTextures { get; set; }

        /// <summary>Texture size cap at extraction (longest side, px): one of <see cref="MaterialData.TEXTURE_SIZES"/>.</summary>
        public int TextureMaxSize { get; set; } = 512;

        /// <summary>
        /// Revit's tint (appearance and bitmap "Tint") in the Realistic colour mode: <see cref="TintMode.Multiply"/>
        /// (Revit's blend, the default) or <see cref="TintMode.Off"/>.
        /// </summary>
        public TintMode RevitTint { get; set; } = TintMode.Multiply;

        /// <summary>
        /// Draw a CC0 proxy texture (by material name, then schema) for materials whose image is missing or unreadable
        /// (on by default). Plain-colour materials are left alone unless the user assigns a proxy.
        /// </summary>
        public bool ProxyMissingTextures { get; set; } = true;

        /// <summary>
        /// Proxy textures take the material's own colour (the image's pattern and shading, the material's hue), so a
        /// white vinyl stays white whatever colour the pack's vinyl is. On by default; off shows the pack's colours.
        /// </summary>
        public bool ProxyMaterialColour { get; set; } = true;

        /// <summary>
        /// Folders searched (by exact file name, recursively) for textures Revit can't find, for every model. Added
        /// from the "Review textures…" window or the app's Textures panel ("Remember this folder").
        /// </summary>
        public List<string> TextureSearchFolders { get; set; } = new();

        /// <summary>Most remembered texture search folders.</summary>
        public const int MAX_TEXTURE_SEARCH_FOLDERS = 20;

        /// <summary>
        /// Remembers a texture search folder (moved to the end if already there; the oldest drops off past the limit).
        /// </summary>
        /// <returns>True if the list changed.</returns>
        public bool AddTextureSearchFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) { return false; }
            string clean = folder.Trim().TrimEnd('\\', '/');
            TextureSearchFolders ??= new List<string>();
            if (TextureSearchFolders.Count > 0 && string.Equals(TextureSearchFolders[^1], clean, StringComparison.OrdinalIgnoreCase)) { return false; }
            TextureSearchFolders.RemoveAll(f => string.Equals(f, clean, StringComparison.OrdinalIgnoreCase));
            TextureSearchFolders.Add(clean);
            if (TextureSearchFolders.Count > MAX_TEXTURE_SEARCH_FOLDERS)
            {
                TextureSearchFolders.RemoveRange(0, TextureSearchFolders.Count - MAX_TEXTURE_SEARCH_FOLDERS);
            }
            return true;
        }

        /// <summary>MSAA samples (0, 2 or 4).</summary>
        public int Msaa { get; set; } = 0;

        /// <summary>Screen-space ambient occlusion in the walkthrough (contact shading in corners and under objects).</summary>
        public bool AmbientOcclusion { get; set; } = true;

        /// <summary>
        /// Material name fragments (case-insensitive) that make an opaque material see-through glass at Go / Export
        /// (empty by default: glass is found by transparency and glass schemas). Not applied to "mirror" materials.
        /// Transparency is baked into the geometry, so changing it in the session takes effect at the next Go / Export.
        /// </summary>
        public List<string> GlassKeywords { get; set; } = new();

        /// <summary>Mouse sensitivity multiplier.</summary>
        public float MouseSensitivity { get; set; } = 1.0f;

        /// <summary>Horizontal field of view in degrees.</summary>
        public float FieldOfView { get; set; } = 90f;

        /// <summary>Invert vertical mouse look.</summary>
        public bool InvertY { get; set; }

        /// <summary>Synchronise presentation to the display refresh rate.</summary>
        public bool VSync { get; set; } = true;

        /// <summary>Round X-D0: the frame rate limit choices (0 = off).</summary>
        public static readonly int[] FRAME_RATE_LIMITS = { 0, 30, 45, 60 };

        /// <summary>Round X-D0: the default frame rate limit (quieter laptop fans).</summary>
        public const int DEFAULT_FRAME_RATE_LIMIT = 30;

        /// <summary>Round X-D0: frames per second the walkthrough waits for (0 = no limit).</summary>
        public int FrameRateLimit { get; set; } = DEFAULT_FRAME_RATE_LIMIT;

        /// <summary>
        /// The nearest of <see cref="FRAME_RATE_LIMITS"/> (a hand-edited settings file); 0 or less is off.
        /// </summary>
        public static int NearestFrameRateLimit(int value)
        {
            if (value <= 0) { return 0; }
            int best = FRAME_RATE_LIMITS[1];
            for (int i = 1; i < FRAME_RATE_LIMITS.Length; i++)
            {
                if (Math.Abs(FRAME_RATE_LIMITS[i] - value) < Math.Abs(best - value)) { best = FRAME_RATE_LIMITS[i]; }
            }
            return best;
        }

        /// <summary>Load comments from the JSON sidecar.</summary>
        public bool LoadComments { get; set; } = true;

        /// <summary>Show the FPS readout.</summary>
        public bool ShowFps { get; set; } = true;

        /// <summary>Round Y-D1: the performance details under the status panel (GPU time per stage, chunks, triangles).</summary>
        public bool ShowPerformance { get; set; }

        /// <summary>
        /// Round Y-D1 (r2): occlusion culling of the main view: 0 off, 1 auto (culls while the view holds enough triangles;
        /// the default), 2 on.
        /// </summary>
        public int OcclusionMode { get; set; } = 1;

        /// <summary>Round Y-D2: draw the opaque scene's depth first so each pixel is lit once (on by default).</summary>
        public bool DepthPrepass { get; set; } = true;

        /// <summary>Units for lengths and areas on screen (review tools round): metric or imperial (per machine).</summary>
        public UnitSystem DisplayUnits { get; set; } = UnitSystem.Metric;

        /// <summary>Imperial lengths as decimal feet (5.33') instead of feet-inches to 1/8" (5' 4").</summary>
        public bool DecimalFeet { get; set; }

        /// <summary>Clash mode (Round C-B): jump straight to a clash instead of a quick flight (per machine).</summary>
        public bool ClashInstantFly { get; set; }

        /// <summary>Clash mode's list shows a picture on each row (Round C-B2: on by default; PICTURES switches it, per machine).</summary>
        public bool ClashRowPictures { get; set; } = true;

        /// <summary>The gun bar at the bottom of the screen (polish round: off by default; the gun wheel's bottom slot switches it).</summary>
        public bool ShowGunBar { get; set; }

        /// <summary>
        /// Key bindings changed from the defaults (input round B2): action id (<see cref="InputAction"/> name) → its
        /// bindings ("Ctrl+Shift+S", "Mouse4", "" for an empty slot). Only changes are stored, so new defaults reach
        /// actions nobody rebound. Per machine; edited in the app's CONTROLS panel.
        /// </summary>
        public Dictionary<string, List<string>> KeyBindings { get; set; } = new(StringComparer.Ordinal);

        /// <summary>Most entries kept (guards against a damaged file; there are fewer actions than this).</summary>
        public const int MAX_KEY_BINDING_ENTRIES = 400;

        /// <summary>
        /// Polish round P-B: the controls defaults version (<see cref="InputCatalog.DEFAULTS_VERSION"/>) the user has seen.
        /// Older than the app's: a one-time toast and NEW / CHANGED tags in CONTROLS. A new install starts at the current
        /// version.
        /// </summary>
        public int ControlsDefaultsVersion { get; set; } = InputCatalog.DEFAULTS_VERSION;

        /// <summary>Round Z-E: the welcome card (first walkthrough) has been seen.</summary>
        public bool WelcomeShown { get; set; }

        /// <summary>
        /// Round Z-E, safe start (BimGo.exe started with Shift held): this process reads default settings with the
        /// whitecard colours, 2x anti-aliasing and ambient occlusion, and never saves them, so a bad settings file or a heavy
        /// setting can't stop it starting.
        /// Not stored. The add-in never sets it.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public static bool SafeStart { get; set; }

        /// <summary>
        /// Extra parameter names to extract per element (instance first, then type). Shown by the Scan gun and
        /// stored in .bimgo files. Empty by default.
        /// </summary>
        public List<string> ExtraParameters { get; set; } = new();

        /// <summary>
        /// The "existing" phase by name: what is there before the works. Only elements that exist in this phase (and
        /// still stand in <see cref="NewPhase"/>). Empty = the phase before the new phase.
        /// Names (not ids) are stored because the settings are shared by every model.
        /// </summary>
        public string ExistingPhase { get; set; } = string.Empty;

        /// <summary>
        /// The "new" phase by name: the walkthrough shows the model as it stands in this phase. Empty = the launch
        /// view's phase, else the last phase.
        /// </summary>
        public string NewPhase { get; set; } = string.Empty;

        /// <summary>
        /// Linked models to extract with each host model: host model key (<c>ProjectInformation.UniqueId</c>) → the
        /// UniqueIds of the ticked RevitLinkInstances. A model with no entry extracts no links (the default); the
        /// Options dialog pre-ticks the saved choice and Refresh (F5) reuses it.
        /// </summary>
        public Dictionary<string, List<string>> LinkedModels { get; set; } = new(StringComparer.Ordinal);

        /// <summary>Most host models remembered in <see cref="LinkedModels"/> (oldest entries are dropped).</summary>
        public const int MAX_LINKED_MODEL_ENTRIES = 200;

        /// <summary>
        /// The link instances (UniqueIds) ticked for a host model; empty when none (never null).
        /// </summary>
        /// <param name="hostModelKey">The host model key.</param>
        public IReadOnlyList<string> LinksFor(string hostModelKey)
        {
            if (string.IsNullOrEmpty(hostModelKey) || LinkedModels == null) { return Array.Empty<string>(); }
            return LinkedModels.TryGetValue(hostModelKey, out List<string> links) && links != null ? links : Array.Empty<string>();
        }

        /// <summary>
        /// Remembers the link instances ticked for a host model (an empty choice removes the entry).
        /// </summary>
        /// <param name="hostModelKey">The host model key.</param>
        /// <param name="linkInstanceIds">The ticked RevitLinkInstance UniqueIds.</param>
        public void SetLinksFor(string hostModelKey, IEnumerable<string> linkInstanceIds)
        {
            if (string.IsNullOrEmpty(hostModelKey)) { return; }
            LinkedModels ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);
            List<string> links = (linkInstanceIds ?? Enumerable.Empty<string>())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            // Keep the list bounded (models not seen for a long time lose their choice: none, the default).
            // Rebuilt rather than edited in place: a Dictionary reuses a removed entry's slot, so after the first
            // removal Keys.First() is no longer the oldest choice and would drop the one just added.
            var ordered = LinkedModels.Where(p => !string.Equals(p.Key, hostModelKey, StringComparison.Ordinal)).ToList();
            if (links.Count > 0) { ordered.Add(new KeyValuePair<string, List<string>>(hostModelKey, links)); }
            int excess = Math.Max(0, ordered.Count - MAX_LINKED_MODEL_ENTRIES);
            LinkedModels = ordered.Skip(excess).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        }

        /// <summary>
        /// Also write a live session's comments, bookmarks and visibility beside the Revit model when its folder is
        /// writable (and take newer copies from there at Go), so colleagues on a shared drive see them. Off: they live
        /// only in BimGo's per-model folder (<see cref="Format.ModelFolders"/>).
        /// </summary>
        public bool SidecarsBesideModel { get; set; }

        /// <summary>
        /// Round Z-B: live sessions keep the comments' markers in the Revit model (the add-in reads this at each sync).
        /// </summary>
        public bool CommentMarkersLive { get; set; } = true;

        /// <summary>Round Z-B: closed comments get no marker (theirs are removed).</summary>
        public bool CommentMarkersRemoveClosed { get; set; }

        /// <summary>Round Z-B: the marker family to load when a model has none (empty: the one shipped with the add-in).</summary>
        public string CommentMarkerFamily { get; set; } = string.Empty;

        /// <summary>The Options window's last tab (0 Load … 6 Player).</summary>
        public int LastOptionsTab { get; set; }

        /// <summary>The walkthrough's coordinate readout (L cycles it; remembered between sessions).</summary>
        public CoordinateReadout CoordinateReadout { get; set; } = CoordinateReadout.Off;

        /// <summary>Section box cap colour, "#RRGGBB" (section box round; default dark grey).</summary>
        public string SectionCapColour { get; set; } = DEFAULT_CAP_COLOUR;

        /// <summary>The default section cap colour.</summary>
        public const string DEFAULT_CAP_COLOUR = "#3D4045";

        /// <summary>The coordinates BCF viewpoints are written in and read with (BCF round; default shared).</summary>
        public Format.BcfCoordinates BcfCoordinates { get; set; } = Format.BcfCoordinates.Shared;

        /// <summary>Upper bound on extra parameters (keeps the Scan panel and file size sensible).</summary>
        public const int MAX_EXTRA_PARAMETERS = 24;

        #region Persistence

        private static readonly JsonSerializerOptions JSON_OPTIONS = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        /// <summary>
        /// The path of the settings file.
        /// </summary>
        public static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BimGo", "settings.json");

        /// <summary>
        /// Loads saved settings, or defaults if none exist or the file can't be read.
        /// </summary>
        /// <returns>A LaunchSettings object.</returns>
        public static LaunchSettings LoadOrDefault()
        {
            if (SafeStart)
            {
                var safe = new LaunchSettings();
                safe.Colour = ColourMode.Whitecard;
                safe.Msaa = 2;
                safe.AmbientOcclusion = true;
                safe.Sanitise();
                return safe;
            }
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    if (JsonSerializer.Deserialize<LaunchSettings>(json, JSON_OPTIONS) is LaunchSettings loaded)
                    {
                        loaded.Sanitise();
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Utilities.Log_Utils.Write($"Settings could not be read, using defaults: {ex.Message}");
            }
            return new LaunchSettings();
        }

        /// <summary>
        /// A deep copy (through the same JSON the settings file uses), e.g. to try the Options window's unsaved choices.
        /// </summary>
        public LaunchSettings Clone()
        {
            LaunchSettings copy = JsonSerializer.Deserialize<LaunchSettings>(JsonSerializer.Serialize(this, JSON_OPTIONS), JSON_OPTIONS) ?? new LaunchSettings();
            copy.Sanitise();
            return copy;
        }

        /// <summary>
        /// Saves the settings. Failures are logged, never thrown.
        /// </summary>
        public void Save()
        {
            if (SafeStart)
            {
                Utilities.Log_Utils.Write("Safe start: settings not saved.");
                return;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                string temp = SettingsPath + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(this, JSON_OPTIONS));
                FileCompat.MoveOverwrite(temp, SettingsPath);
            }
            catch (Exception ex)
            {
                Utilities.Log_Utils.Write($"Settings could not be saved: {ex.Message}");
            }
        }

        /// <summary>
        /// Clamps values into valid ranges (guards against hand-edited files).
        /// </summary>
        public void Sanitise()
        {
            EnabledCategories ??= Scene.CategoryCatalog.DefaultEnabledKeys();
            CommentMarkerFamily = CommentMarkerFamily?.Trim().Trim('"') ?? string.Empty; // Round Z-B
            ExtraParameters = (ExtraParameters ?? new List<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim())
                .Distinct(StringComparer.Ordinal)
                .Take(MAX_EXTRA_PARAMETERS)
                .ToList();
            LinkedModels = LinkedModels == null
                ? new Dictionary<string, List<string>>(StringComparer.Ordinal)
                : LinkedModels
                    .Where(p => !string.IsNullOrEmpty(p.Key) && p.Value != null && p.Value.Count > 0)
                    .ToDictionary(p => p.Key, p => p.Value.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
            HelperSubcategoryKeywords = (HelperSubcategoryKeywords ?? DefaultHelperKeywords())
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(40)
                .ToList();
            ExistingPhase = ExistingPhase?.Trim() ?? string.Empty;
            NewPhase = NewPhase?.Trim() ?? string.Empty;
            if (!Enum.IsDefined(CoordinateReadout.GetType(), CoordinateReadout)) { CoordinateReadout = CoordinateReadout.Off; }
            if (!Enum.IsDefined(BcfCoordinates.GetType(), BcfCoordinates)) { BcfCoordinates = Format.BcfCoordinates.Shared; }
            if (!TryParseColour(SectionCapColour, out _)) { SectionCapColour = DEFAULT_CAP_COLOUR; }
            if (!Enum.IsDefined(Colour.GetType(), Colour)) { Colour = ColourMode.Material; }
            TextureMaxSize = MaterialData.NearestTextureSize(TextureMaxSize);
            if (RevitTint != TintMode.Off) { RevitTint = TintMode.Multiply; } // unknown and retired values
            TextureSearchFolders = (TextureSearchFolders ?? new List<string>())
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.Trim().TrimEnd('\\', '/'))
                .Where(f => f.Length > 0)
                .Reverse()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MAX_TEXTURE_SEARCH_FOLDERS)
                .Reverse()
                .ToList();
            GlassKeywords = MaterialOverrides.CleanKeywords(GlassKeywords);
            TriangleThreshold = BimGo.NumericCompat.Clamp(TriangleThreshold, 100, 5_000_000);
            Msaa = Msaa >= 4 ? 4 : Msaa >= 2 ? 2 : 0;
            MouseSensitivity = BimGo.NumericCompat.Clamp(MouseSensitivity, 0.1f, 3f);
            FieldOfView = BimGo.NumericCompat.Clamp(FieldOfView, 60f, 120f);
            if (!Enum.IsDefined(DisplayUnits.GetType(), DisplayUnits)) { DisplayUnits = UnitSystem.Metric; }

            KeyBindings = CleanKeyBindings(KeyBindings);
            ControlsDefaultsVersion = Math.Max(0, ControlsDefaultsVersion);
            OcclusionMode = BimGo.NumericCompat.Clamp(OcclusionMode, 0, 2); // Y-D1 r2
            LastOptionsTab = BimGo.NumericCompat.Clamp(LastOptionsTab, 0, 6);
        }

        #endregion

        /// <summary>
        /// Drops empty ids and null lists, trims, keeps the first of duplicate ids and at most
        /// <see cref="KeyMap.MAX_SLOTS"/> keys per action (the keys themselves are checked when the map reads them).
        /// </summary>
        private static Dictionary<string, List<string>> CleanKeyBindings(Dictionary<string, List<string>> bindings)
        {
            var clean = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (bindings == null) { return clean; }
            foreach (KeyValuePair<string, List<string>> pair in bindings)
            {
                if (clean.Count >= MAX_KEY_BINDING_ENTRIES) { break; }
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null) { continue; }
                string id = pair.Key.Trim();
                if (InputCatalog.Get(InputCatalog.FromId(id)) == null) { continue; }
                if (clean.ContainsKey(id)) { continue; }
                clean[id] = pair.Value.Take(KeyMap.MAX_SLOTS).Select(k => k?.Trim() ?? string.Empty).ToList();
            }
            return clean;
        }

        /// <summary>Reads "#RRGGBB" (the # optional) as 0xRRGGBB.</summary>
        /// <returns>False when the text isn't a colour.</returns>
        public static bool TryParseColour(string text, out uint rgb)
        {
            rgb = 0;
            string hex = (text ?? string.Empty).Trim().TrimStart('#');
            return hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out rgb);
        }
    }
}
