// The class belongs to the Scene namespace
namespace BimGo.Scene
{
    /// <summary>
    /// QOL round: the glass material override (Revit options window → Materials, and pause menu → Appearance). Glass
    /// (see-through) is baked into the geometry, so its keywords only act at Go / Export.
    /// </summary>
    public static class MaterialOverrides
    {
        /// <summary>Most keywords kept per list.</summary>
        public const int MAX_KEYWORDS = 40;

        /// <summary>
        /// Trims, drops blanks and duplicates (case-insensitive) and caps the count.
        /// </summary>
        public static List<string> CleanKeywords(IEnumerable<string> keywords)
        {
            return (keywords ?? Enumerable.Empty<string>())
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MAX_KEYWORDS)
                .ToList();
        }

        /// <summary>
        /// Splits a comma / semicolon separated list typed by the user.
        /// </summary>
        public static List<string> ParseKeywords(string text) =>
            CleanKeywords((text ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The list as the user types it ("glazing, pane").</summary>
        public static string FormatKeywords(IEnumerable<string> keywords) => string.Join(", ", keywords ?? Enumerable.Empty<string>());

        /// <summary>
        /// True when <paramref name="name"/> contains any keyword (case-insensitive).
        /// </summary>
        public static bool Matches(string name, IReadOnlyList<string> keywords)
        {
            if (string.IsNullOrEmpty(name) || keywords == null) { return false; }
            for (int i = 0; i < keywords.Count; i++)
            {
                if (!string.IsNullOrEmpty(keywords[i]) && name.Contains(keywords[i], StringComparison.OrdinalIgnoreCase)) { return true; }
            }
            return false;
        }
    }
}
