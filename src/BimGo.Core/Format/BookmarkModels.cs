using System.Numerics;
using System.Text.Json.Serialization;

// The class belongs to the Format namespace
namespace BimGo.Format
{
    /// <summary>
    /// One saved viewpoint: where the player stood and which way they looked. Positions are metres in Revit's internal
    /// coordinate system (like comments), so a bookmark stays put across snapshots whose scene origin differs.
    /// Stored in a .bimgo file's bookmarks.json, or (live Revit sessions) in &lt;model&gt;.bimgo-bookmarks.json beside the model.
    /// </summary>
    public sealed class BookmarkRecord
    {
        /// <summary>Stable id (GUID, no dashes).</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>The name shown in the list and on the map.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Who made it.</summary>
        public string Author { get; set; } = Environment.UserName;

        /// <summary>When it was made.</summary>
        public DateTimeOffset Created { get; set; } = DateTimeOffset.Now;

        /// <summary>Feet position X (Revit internal metres).</summary>
        public double X { get; set; }

        /// <summary>Feet position Y (Revit internal metres).</summary>
        public double Y { get; set; }

        /// <summary>Feet position Z (Revit internal metres).</summary>
        public double Z { get; set; }

        /// <summary>Look direction about +Z (radians, 0 = +X, counter-clockwise).</summary>
        public float Yaw { get; set; }

        /// <summary>Look pitch (radians, positive = up).</summary>
        public float Pitch { get; set; }

        /// <summary>True if the player was flying (no-clip) when it was saved.</summary>
        public bool Flying { get; set; }

        /// <summary>The level name at the time (for the list; informational).</summary>
        public string Level { get; set; } = string.Empty;

        /// <summary>
        /// The sun's date and time when the bookmark was saved with shadows on (GO restores it and turns shadows on),
        /// else null.
        /// </summary>
        public SunTime Sun { get; set; }

        /// <summary>
        /// The section cut when the bookmark was set (section box round): GO restores it; a cut with nothing on
        /// clears the cut; null (older bookmarks) leaves the current cut alone.
        /// </summary>
        public Scene.SectionCut Section { get; set; }

        /// <summary>
        /// What was hidden when the bookmark was set: hidden categories, links and elements. GO restores it
        /// (an empty set shows everything); null (older bookmarks) leaves visibility alone. The ground
        /// offset and the section are not kept here (the section has its own field).
        /// </summary>
        public VisibilitySettings Visibility { get; set; }

        /// <summary>
        /// The standing eye height when the bookmark was set (metres): GO uses it, so a view saved seated replays seated.
        /// Null (older bookmarks) keeps the current eye height.
        /// </summary>
        public float? EyeHeight { get; set; }

        /// <summary>
        /// Polish round P-C: true when the player was crouching (walking, not flying) when it was saved: GO arrives
        /// crouched (crouch or jump stands up). Not written when false.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Crouched { get; set; }

        /// <summary>
        /// Polish round P-C: the colour profile showing when it was saved (the profile's id; "" = none showing). GO and the
        /// the profile setting applies (or switches profiles off); null (older bookmarks) leaves it alone. Profiles themselves
        /// stay the model's (visibility.json).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string ColourProfile { get; set; }

        /// <summary>
        /// A small picture of the view (base64 JPEG, about 192 × 108 px, a few kB) for the bookmark list, or null.
        /// </summary>
        public string Thumbnail { get; set; }

        /// <summary>Scene-local feet position (not serialised).</summary>
        [JsonIgnore]
        public Vector3 Local { get; set; }

        /// <summary>Pre-formatted "Level · author · date" line for lists (not serialised).</summary>
        [JsonIgnore]
        public string Detail { get; set; } = string.Empty;
    }

    /// <summary>
    /// A set of bookmarks (bookmarks.json inside a .bimgo, or the sidecar beside a Revit model). Order is the user's
    /// order: Shift+1..9 (by default) jump to the first nine.
    /// </summary>
    public sealed class BookmarkDocument
    {
        public int Version { get; set; } = 1;
        public string Model { get; set; } = string.Empty;
        public string Units { get; set; } = "metres, Revit internal coordinates; angles in radians";
        public List<BookmarkRecord> Bookmarks { get; set; } = new();

        /// <summary>
        /// The saved home viewpoint (Shift+H / SET HOME HERE): walkthroughs of this model start here and H returns
        /// here. Null until a home is set.
        /// </summary>
        public BookmarkRecord Home { get; set; }

        /// <summary>True when there is nothing to save (no bookmarks and no home).</summary>
        [JsonIgnore]
        public bool IsEmpty => (Bookmarks?.Count ?? 0) == 0 && Home == null;

        /// <summary>
        /// Drops null and unusable records (no name, non-finite position). Returns the document for chaining.
        /// </summary>
        public BookmarkDocument Clean()
        {
            Bookmarks ??= new List<BookmarkRecord>();
            Bookmarks.RemoveAll(b => b == null || !BimGo.NumericCompat.IsFinite(b.X) || !BimGo.NumericCompat.IsFinite(b.Y) || !BimGo.NumericCompat.IsFinite(b.Z)
                || !BimGo.NumericCompat.IsFinite(b.Yaw) || !BimGo.NumericCompat.IsFinite(b.Pitch));
            if (Home != null && (!BimGo.NumericCompat.IsFinite(Home.X) || !BimGo.NumericCompat.IsFinite(Home.Y) || !BimGo.NumericCompat.IsFinite(Home.Z)
                || !BimGo.NumericCompat.IsFinite(Home.Yaw) || !BimGo.NumericCompat.IsFinite(Home.Pitch)))
            {
                Home = null;
            }
            foreach (BookmarkRecord bookmark in Bookmarks)
            {
                if (string.IsNullOrWhiteSpace(bookmark.Name)) { bookmark.Name = "Viewpoint"; }
                bookmark.Id = string.IsNullOrWhiteSpace(bookmark.Id) ? Guid.NewGuid().ToString("N") : bookmark.Id;
                bookmark.Section?.Clean();
                if (bookmark.Visibility != null)
                {
                    bookmark.Visibility.Clean();
                    bookmark.Visibility.GroundOffset = null;
                    bookmark.Visibility.Section = null;
                }
                if (bookmark.EyeHeight is float eye)
                {
                    bookmark.EyeHeight = BimGo.NumericCompat.IsFinite(eye)
                        ? BimGo.NumericCompat.Clamp(eye, Scene.LaunchSettings.MIN_EYE_HEIGHT, Scene.LaunchSettings.MAX_EYE_HEIGHT) : null;
                }
            }
            return this;
        }

    }
}
