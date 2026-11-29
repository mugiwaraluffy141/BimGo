using BimGo.Rendering;

// The class belongs to the Guns namespace
namespace BimGo.Game.Guns
{
    /// <summary>
    /// The gun bar symbols, drawn procedurally with <see cref="UiBatch"/> primitives (no image assets, crisp at any DPI).
    /// Each icon is laid out on a 24-unit grid centred on (cx, cy); one unit = size / 24.
    /// </summary>
    internal static class GunIcons
    {
        #region Icons

        /// <summary>Scan: a reticle.</summary>
        public static void Scan(UiBatch ui, float cx, float cy, float size, uint colour)
        {
            float u = size / 24f, w = 2f * u;
            ui.Ring(cx, cy, 6.5f * u, w, colour, 28);
            ui.Line(cx, cy - 11f * u, cx, cy - 7.5f * u, w, colour);
            ui.Line(cx, cy + 7.5f * u, cx, cy + 11f * u, w, colour);
            ui.Line(cx - 11f * u, cy, cx - 7.5f * u, cy, w, colour);
            ui.Line(cx + 7.5f * u, cy, cx + 11f * u, cy, w, colour);
            ui.Circle(cx, cy, 1.8f * u, colour, 10);
        }

        /// <summary>Measure: a dimension line with arrows and extension lines.</summary>
        public static void Measure(UiBatch ui, float cx, float cy, float size, uint colour)
        {
            float u = size / 24f, w = 2f * u;
            ui.Line(cx - 10f * u, cy - 7f * u, cx - 10f * u, cy + 7f * u, w, colour);
            ui.Line(cx + 10f * u, cy - 7f * u, cx + 10f * u, cy + 7f * u, w, colour);
            ui.Line(cx - 7f * u, cy, cx + 7f * u, cy, w, colour);
            Arrowhead(ui, cx - 8.5f * u, cy, -1f, 0f, 4.5f * u, colour);
            Arrowhead(ui, cx + 8.5f * u, cy, 1f, 0f, 4.5f * u, colour);
            for (int i = -1; i <= 1; i++) { ui.Line(cx + i * 4f * u, cy - 4f * u, cx + i * 4f * u, cy - 2f * u, 1.4f * u, colour); }
        }

        /// <summary>Comment: a speech bubble with three dots.</summary>
        public static void Comment(UiBatch ui, float cx, float cy, float size, uint colour)
        {
            float u = size / 24f, w = 2f * u;
            float left = cx - 10f * u, right = cx + 10f * u, top = cy - 8f * u, bottom = cy + 5f * u;
            ui.Line(left, top, right, top, w, colour);
            ui.Line(right, top - u, right, bottom + u, w, colour);
            ui.Line(left, top - u, left, bottom + u, w, colour);
            ui.Line(left, bottom, cx - 3f * u, bottom, w, colour);
            ui.Line(cx + 1f * u, bottom, right, bottom, w, colour);
            ui.Line(cx - 3f * u, bottom, cx - 5f * u, cy + 10f * u, w, colour);
            ui.Line(cx - 5f * u, cy + 10f * u, cx + 1.5f * u, bottom - 0.5f * u, w, colour);
            for (int i = -1; i <= 1; i++) { ui.Circle(cx + i * 4.5f * u, cy - 1.5f * u, 1.5f * u, colour, 8); }
        }

        #endregion

        #region Helpers

        /// <summary>A filled arrowhead with its tip at (x, y) pointing along (dx, dy).</summary>
        public static void Arrowhead(UiBatch ui, float x, float y, float dx, float dy, float length, uint colour)
        {
            float nx = -dy, ny = dx;
            float bx = x - dx * length, by = y - dy * length;
            float half = length * 0.6f;
            ui.Triangle(x, y, bx + nx * half, by + ny * half, bx - nx * half, by - ny * half, colour);
        }

        #endregion
    }
}
