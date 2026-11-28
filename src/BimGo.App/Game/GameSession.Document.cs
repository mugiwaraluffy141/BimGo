using BimGo.Audio;
using BimGo.Format;
using BimGo.Platform;
using BimGo.Sources;
using BimGo.Scene;

// The class belongs to the Game namespace
namespace BimGo.Game
{
    /// <summary>Saving, unsaved review state and host messages for an open document.</summary>
    internal sealed partial class GameSession
    {
        private int _savedCommentRevision;
        private int _savedBookmarkRevision;
        private int _savedLightProfileRevision;
        private float _noticeTimer;
        private string _lastTitle;

        /// <summary>True for a standalone .bimgo file.</summary>
        public bool IsFileMode => !Source.IsRevit;

        /// <summary>The open file's path (standalone), or null.</summary>
        public string DocumentPath { get; private set; }

        /// <summary>True if a standalone file has unsaved review data.</summary>
        public bool IsDirty => IsFileMode && Comments != null && Bookmarks != null &&
            (Comments.Revision != _savedCommentRevision || Bookmarks.Revision != _savedBookmarkRevision || SunDirty || VisibilityDirty
             || _materialsRevision != _savedMaterialsRevision || ClashesDirty || _lightProfileRevision != _savedLightProfileRevision
             || MeasurementsDirty);

        /// <summary>The document's display name (file name, or the Revit model title).</summary>
        public string DocumentName => IsFileMode && !string.IsNullOrEmpty(DocumentPath) ? Path.GetFileName(DocumentPath) : Scene.ModelTitle;

        private void MarkSaved()
        {
            _savedMaterialsRevision = _materialsRevision;
            _savedCommentRevision = Comments?.Revision ?? 0;
            _savedBookmarkRevision = Bookmarks?.Revision ?? 0;
            _savedLightProfileRevision = _lightProfileRevision;
            _savedMeasurementRevision = _measurementRevision;
            _savedSunRevision = _sunRevision;
            _savedVisibilityRevision = _visibilityRevision;
            _savedClashRevision = _clashRevision;
            UpdateTitle();
        }

        private void UpdateTitle()
        {
            string title = IsFileMode
                ? $"BimGo — {DocumentName}{(IsDirty ? " *" : string.Empty)}"
                : $"BimGo — {Scene.ModelTitle} · Revit";
            if (title == _lastTitle) { return; }
            _lastTitle = title;
            _window.SetTitle(title);
        }

        /// <summary>Saves the snapshot and review data as a .bimgo file.</summary>
        public bool Save(bool saveAs)
        {
            _window.SetCaptured(false);
            _window.Input.ReleaseAll();

            string path = IsFileMode && !saveAs ? DocumentPath : null;
            if (string.IsNullOrEmpty(path))
            {
                string suggestedName = (IsFileMode ? Path.GetFileNameWithoutExtension(DocumentName) : SafeFileName(Scene.ModelTitle)) + BimGoFormat.EXTENSION;
                path = FileDialogs.ShowSave(_window.Handle, IsFileMode ? "Save BimGo model as" : "Save walkthrough as a BimGo model",
                    BimGoFormat.DIALOG_FILTER, SuggestedFolder(), suggestedName, BimGoFormat.EXTENSION);
                if (path == null) { return false; }
                if (!BimGoFormat.HasExtension(path)) { path += BimGoFormat.EXTENSION; }
            }

            byte[] thumbnail = CaptureFileThumbnail() ?? _options.Document?.Thumbnail;
            var document = new BimGoDocument
            {
                Thumbnail = thumbnail,
                Scene = Scene,
                Comments = Comments.ToDocument(),
                Bookmarks = Bookmarks.ToDocument(),
                LightProfiles = LightProfilesForSave(),
                Measurements = MeasurementsForSave(),
                Sun = _sun?.Copy(),
                Visibility = ToVisibilitySettings(),
                Materials = MaterialsChanged ? CurrentMaterials : null,
                Clashes = ClashBytesForSave(),
                CreatedUtc = _options.Document?.CreatedUtc ?? Scene.Provenance?.ExtractedUtc ?? DateTime.UtcNow,
                Path = path
            };

            var progress = new Utilities.OperationProgress();
            progress.Begin("Writing the .bimgo file", 0.0, 1.0);
            string error = null;
            bool written = ProgressScreen.Run(_window, _ui, $"Saving {Path.GetFileName(path)}", progress,
                () => BimGoWriter.Write(path, document, _options.Writer, FileKinds.SAVE, out error, progress: progress), cancelOnClose: false);
            _window.Input.ReleaseAll();
            if (!written)
            {
                bool cancelled = progress.CancelRequested;
                Sound.Play(cancelled ? SoundId.UiClick : SoundId.Error);
                Toast(cancelled ? "Save cancelled: the file on disk was not changed." : $"The model could not be saved: {error}", 5f, important: !cancelled);
                return false;
            }

            if (IsFileMode)
            {
                DocumentPath = path;
                if (Source is FileModelSource fileSource) { fileSource.DisplayName = Path.GetFileName(path); }
                MarkSaved();
            }
            _options.OnSaved?.Invoke(path);
            Sound.Play(SoundId.Commit);
            Toast($"Saved {Path.GetFileName(path)}", 2.6f);
            return true;
        }

        private bool ConfirmDiscardOrSave()
        {
            if (!IsDirty) { return true; }
            _window.SetCaptured(false);
            _window.Input.ReleaseAll();
            FileDialogs.Answer answer = FileDialogs.AskYesNoCancel(
                _window.Handle,
                $"Save changes to {DocumentName}?\n\n{Comments.Comments.Count} comment(s), {Bookmarks.Bookmarks.Count} bookmark(s).",
                "BimGo");
            return answer switch
            {
                FileDialogs.Answer.Yes => Save(saveAs: false),
                FileDialogs.Answer.No => true,
                _ => false
            };
        }

        private string SuggestedFolder()
        {
            try
            {
                string folder = !string.IsNullOrEmpty(DocumentPath) ? Path.GetDirectoryName(DocumentPath) : null;
                if (string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(Scene.Provenance?.ModelPath) && Path.IsPathRooted(Scene.Provenance.ModelPath))
                {
                    folder = Path.GetDirectoryName(Scene.Provenance.ModelPath);
                }
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) { return folder; }
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private static string SafeFileName(string name) => Utilities.FileNames.Safe(name);

        private void PollHost(float dt)
        {
            UpdateLive();
            UpdateRevitViews();
            UpdateCommentMarkers();
            UpdateSun(dt);
            UpdateScreenshot();
            UpdateVisibilitySidecar(dt);

            while (_window.TryTakeDroppedFile(out string dropped))
            {
                if (_options.OnOpenRequest != null)
                {
                    string message = _options.OnOpenRequest(dropped);
                    if (message != null) { Toast(message, 4f); }
                }
                else { Toast("Open .bimgo files in the BimGo app", 3f); }
            }

            _noticeTimer += dt;
            if (_noticeTimer < 1f || _options.PollNotices == null) { return; }
            _noticeTimer = 0f;
            string notice = _options.PollNotices();
            if (notice != null) { Toast(notice, 4f); }
        }
    }
}
