// The class belongs to the Extraction namespace
namespace BimGo.Extraction
{
    /// <summary>
    /// Which materials are drawn see-through (glass) or opaque (mirror) by name, for the vertex alpha at extraction.
    /// <para>The one keyword exception (agreed 2026-10-08): a material whose name contains "mirror" is drawn opaque
    /// whatever its appearance, because mirrors are often modelled with a glass appearance. A glass keyword (the Glass
    /// keywords setting) in the name makes an opaque material see-through glass; a "mirror" never is.</para>
    /// </summary>
    internal static class GlassDetection
    {
        private static IReadOnlyList<string> _glassKeywords = Array.Empty<string>();

        /// <summary>
        /// Takes the glass keywords from the settings (Go / Export). Call before reading.
        /// </summary>
        public static void Configure(BimGo.Scene.LaunchSettings settings)
        {
            _glassKeywords = BimGo.Scene.MaterialOverrides.CleanKeywords(settings?.GlassKeywords);
        }

        /// <summary>A material whose name contains "mirror" (drawn opaque, wins over the glass rule).</summary>
        public static bool IsMirrorByName(Material material)
        {
            try { return material?.Name?.Contains("mirror", StringComparison.OrdinalIgnoreCase) == true; }
            catch { return false; }
        }

        /// <summary>A glass keyword in the name makes an opaque material see-through glass (never a "mirror" one).</summary>
        public static bool IsGlassByName(Material material)
        {
            try { return _glassKeywords.Count > 0 && !IsMirrorByName(material) && BimGo.Scene.MaterialOverrides.Matches(material?.Name, _glassKeywords); }
            catch { return false; }
        }
    }
}
