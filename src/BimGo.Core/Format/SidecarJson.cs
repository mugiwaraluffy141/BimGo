using System.Text.Json;

// The class belongs to the Format namespace
namespace BimGo.Format
{
    /// <summary>
    /// Shared read / atomic write for the small JSON sidecars of a Revit model (bookmarks, visibility), kept in
    /// its BimGo model folder (<see cref="ModelFolders"/>) or, for older snapshots, beside the model. Same JSON
    /// settings as the entries inside a .bimgo. Never throws.
    /// </summary>
    internal static class SidecarJson
    {
        /// <summary>
        /// The sidecar with <paramref name="suffix"/> that goes with a comments sidecar (same folder and base name), or null.
        /// </summary>
        public static string BesideComments(string commentsSidecarPath, string suffix)
        {
            if (string.IsNullOrWhiteSpace(commentsSidecarPath)) { return null; }

            // In a per-model folder the files have fixed names (comments.json → bookmarks.json…)
            string modelFolder = ModelFolders.FolderOf(commentsSidecarPath);
            string folderFile = modelFolder == null ? null : ModelFolders.FileForSuffix(suffix);
            if (folderFile != null) { return Path.Combine(modelFolder, folderFile); }

            string basePath = commentsSidecarPath.EndsWith(BimGoFormat.SIDECAR_SUFFIX, StringComparison.OrdinalIgnoreCase)
                ? commentsSidecarPath[..^BimGoFormat.SIDECAR_SUFFIX.Length]
                : Path.Combine(Path.GetDirectoryName(commentsSidecarPath) ?? string.Empty, Path.GetFileNameWithoutExtension(commentsSidecarPath));
            return basePath + suffix;
        }

        /// <summary>
        /// Reads a sidecar.
        /// </summary>
        /// <param name="path">The path.</param>
        /// <param name="what">What it holds, for messages ("Bookmarks").</param>
        /// <param name="error">A reason on failure (null when the file simply doesn't exist).</param>
        /// <returns>The value, or null if the file doesn't exist or can't be read.</returns>
        public static T Read<T>(string path, string what, out string error) where T : class
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { return null; }
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), BimGoFormat.JSON_INDENTED);
            }
            catch (Exception ex)
            {
                error = $"{what} could not be read: {ex.Message}";
                Utilities.Log_Utils.Write(error);
                return null;
            }
        }

        /// <summary>
        /// Writes a sidecar atomically (temp file, then replace).
        /// </summary>
        /// <returns>True on success.</returns>
        public static bool Write<T>(string path, T value, string what, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(value, BimGoFormat.JSON_INDENTED));
                FileCompat.MoveOverwrite(temp, path);
                ModelFolders.MirrorAfterWrite(path);
                return true;
            }
            catch (Exception ex)
            {
                error = $"{what} could not be saved: {ex.Message}";
                Utilities.Log_Utils.Write(error);
                return false;
            }
        }
    }
}
