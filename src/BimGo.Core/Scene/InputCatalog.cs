// The class belongs to the Scene namespace
namespace BimGo.Scene
{
    /// <summary>
    /// Groups of actions (input round B2): a heading in the CONTROLS panel, F1 help and docs/controls.md. Which groups are
    /// live at the same time is decided by <see cref="InputCatalog.Situations"/>, not by the group alone.
    /// </summary>
    public enum InputContext : byte
    {
        General,
        Movement,
        Guns,
        Tools,
        ScanGun,
        MeasureGun,
        CommentGun,
        Markup,
        SectionEditor,
        SunPanel,

        /// <summary>Clash mode (Round C-B): the docked clash list, free cursor, flying.</summary>
        Clashes,

        /// <summary>The Settings panel's own key.</summary>
        PauseMenu,


        /// <summary>Keys that can't be rebound (Esc, menus and panels' mouse, Alt+F4). Listed for reference and clash checks.</summary>
        Fixed,

        /// <summary>A selected Test or Set in the clash setup panel, outside text/overlay focus.</summary>
        ClashSetup,

        /// <summary>The paused Issues list and issue detail panel, outside editing/overlay focus.</summary>
        Issues
    }

    /// <summary>
    /// How an action reads its keys. Only matters for what can be bound: a held action can't use the wheel.
    /// </summary>
    public enum ActionKind : byte
    {
        /// <summary>Fires once when the key goes down.</summary>
        Press,

        /// <summary>Fires when the key goes down and again on keyboard auto-repeat (stepping).</summary>
        Repeat,

        /// <summary>Read while held (movement, run, fine adjustment).</summary>
        Hold
    }

    /// <summary>
    /// Every input action in BimGo (input round B2): the one place keys are named. Code asks for actions
    /// (<c>input.Pressed(InputAction.Save)</c>), never for raw keys; only text boxes read typed characters directly.
    /// The enum names are the ids stored in settings.json and keymap files: <b>never rename one</b> (add new ones at the
    /// end of their group and give a retired one's id no new meaning).
    /// </summary>
    public enum InputAction : ushort
    {
        None = 0,

        // General
        Help, Fullscreen, Screenshot, HideUi, Minimap, Refresh, Save, SaveAs,
        RevitViewNew, RevitViewUpdate, // Round X-E: a Revit view from here (live)

        // Movement
        MoveForward, MoveBack, MoveLeft, MoveRight, Jump, Run, Crouch, Fly, LevelUp, LevelDown, GoHome, SetHome, FindRoom,
        LookUp, LookDown, LookLeft, LookRight,

        // Guns
        Gun1, Gun2, Gun4, GunPrimary, GunSecondary, ClearMarkers, Unarmed,

        // Views and tools
        AddBookmark, Bookmark1, Bookmark2, Bookmark3, Bookmark4, Bookmark5, Bookmark6, Bookmark7, Bookmark8, Bookmark9,
        Coordinates, Lights, Shadows, SunPanel, SunEarlier, SunEarlierFine, SunLater, SunLaterFine,
        SectionBox, SectionPlane, SectionClear, ClashMode, GridsPanel, GridsCycle, ColourProfile,
        FixtureProfile, // Round Y-C2: the aimed fixture's own light profile
        RoomTags, // Round Z-A: floating room tags on / off

        // Gun keys
        ScanSelectInRevit, ScanHide, ScanIsolate, MeasureNormal, CommentEdit,
        MeasureShowAll, MeasureExport, // Round Y-A: saved measurements

        // Markup editor
        MarkupArrow, MarkupBox, MarkupEllipse, MarkupPen, MarkupText,
        MarkupColour1, MarkupColour2, MarkupColour3, MarkupColour4, MarkupColour5, MarkupUndo, MarkupRedo, MarkupSave,

        // Section box editor and sun panel
        SectionFreeDrag, SunPlay,

        // Clash mode (Round C-B)
        ClashNext, ClashPrevious, ClashFrame, ClashStatusNew, ClashStatusActive, ClashStatusReviewed, ClashStatusApproved,
        ClashStatusResolved, ClashSelectInRevit, ClashFlyUp, ClashFlyDown, ClashView, ClashSectionToggle,
        ClashSelectAll, ClashPictures, ClashGroup, ClashUngroup,
        ClashPickPoints,

        // Settings panel
        MenuPreview,

        // Fixed (not rebindable)
        Back, CloseWindow, Click, DragLook, FineAdjust, OpenFile,

        // Clash setup (appended to preserve existing numeric action values too)
        SetupRename, SetupCopy, SetupPaste, SetupDelete, SetupContextMenu,

        // Clash review row commands (no Paste/duplication semantics)
        ClashCopyInfo, ClashGroupRename, ClashRowContextMenu,

        // Issues list/detail (text editing and replies keep their own contracts)
        IssuesCopy, IssuesDelete, IssuesContextMenu,

        // Read-only Inspect/Measure panel commands
        ScanCopyInfo, MeasureCopyInfo
    }

    /// <summary>
    /// One action: its group, label, kind and default keys (at most <see cref="KeyMap.MAX_SLOTS"/>).
    /// </summary>
    public sealed class ActionDef
    {
        internal ActionDef(InputAction action, InputContext context, string label, ActionKind kind, KeyChord[] defaults, bool isFixed, bool everywhere)
        {
            Action = action;
            Context = context;
            Label = label;
            Kind = kind;
            Defaults = defaults;
            IsFixed = isFixed;
            Everywhere = everywhere;
        }

        /// <summary>The action.</summary>
        public InputAction Action { get; }

        /// <summary>Stored id (the enum name).</summary>
        public string Id => Action.ToString();

        /// <summary>Its group.</summary>
        public InputContext Context { get; }

        /// <summary>What it does, as the CONTROLS panel, help and docs/controls.md show it.</summary>
        public string Label { get; }

        /// <summary>How it reads its keys.</summary>
        public ActionKind Kind { get; }

        /// <summary>Default bindings (primary first).</summary>
        public IReadOnlyList<KeyChord> Defaults { get; }

        /// <summary>True when it can't be rebound.</summary>
        public bool IsFixed { get; }

        /// <summary>True for fixed keys live in every situation (Esc, Alt+F4).</summary>
        public bool Everywhere { get; }
    }

    /// <summary>
    /// A state of the app with the actions that can fire in it (walking with the Scan gun, holding an element, the
    /// markup editor…). Two actions clash when some situation holds both and they share a binding.
    /// </summary>
    public sealed class InputSituation
    {
        internal InputSituation(string name, InputContext[] contexts, InputAction[] extra, HelpEntry[] help = null)
        {
            Name = name;
            Contexts = contexts;
            Extra = extra;
            Help = help ?? Array.Empty<HelpEntry>();
        }

        /// <summary>Name for clash messages and the F1 sheet's title (the app finds a situation by it).</summary>
        public string Name { get; }

        /// <summary>
        /// Polish round P-B: the F1 sheet's rows here, most used first (about 12–16; the sheet drops rows that don't fit
        /// and always ends with "MORE → CONTROLS" and the F1 row).
        /// </summary>
        public IReadOnlyList<HelpEntry> Help { get; }

        /// <summary>Groups live in full.</summary>
        public IReadOnlyList<InputContext> Contexts { get; }

        /// <summary>Single actions of other groups that are also live (e.g. the editors' close keys).</summary>
        public IReadOnlyList<InputAction> Extra { get; }

        /// <summary>True when the action can fire in this situation.</summary>
        public bool Contains(InputAction action)
        {
            ActionDef def = InputCatalog.Get(action);
            if (def == null) { return false; }
            if (def.Everywhere) { return true; }
            for (int i = 0; i < Contexts.Count; i++)
            {
                if (Contexts[i] == def.Context) { return true; }
            }
            for (int i = 0; i < Extra.Count; i++)
            {
                if (Extra[i] == action) { return true; }
            }
            return false;
        }
    }

    /// <summary>
    /// One row of the generated F1 sheet: a short label and the actions whose keys it shows. Several
    /// actions read as one row (move: WASD; status 1–5); <see cref="KeyText"/> stands in for the key column when the
    /// keyboard side isn't a binding (looking with the mouse).
    /// </summary>
    public sealed class HelpEntry
    {
        internal HelpEntry(string label, string keyText, InputAction[] actions)
        {
            Label = label;
            KeyText = keyText;
            Actions = actions;
        }

        /// <summary>What the row does (short).</summary>
        public string Label { get; }

        /// <summary>Fixed key-column text (null: the actions' keys).</summary>
        public string KeyText { get; }

        /// <summary>The actions shown by this row.</summary>
        public IReadOnlyList<InputAction> Actions { get; }
    }

    /// <summary>
    /// A default that changed in a controls defaults version: a new action or new keys
    /// binding for an existing one. The app shows a one-time toast and NEW / CHANGED tags for the versions a user hasn't
    /// seen (settings <c>ControlsDefaultsVersion</c>).
    /// </summary>
    public readonly record struct DefaultsChange(int Version, InputAction Action, bool Added, string Was);

    /// <summary>
    /// The catalogue of actions and their default keys (input round B2): the single source for the action map, the
    /// CONTROLS panel, F1 help, docs/controls.md and the default-clash tests. Polish round P-B's hotkey review changed a few
    /// defaults (<see cref="DefaultsChanges"/>, <see cref="DEFAULTS_VERSION"/>) and gave each situation its F1 rows.
    /// </summary>
    public static class InputCatalog
    {
        #region Definitions

        private static readonly ActionDef[] DEFS = BuildDefinitions();
        private static readonly ActionDef[] BY_ACTION = Index(DEFS);

        /// <summary>Highest action value + 1 (array size for per-action tables).</summary>
        public static int ActionCount => BY_ACTION.Length;

        /// <summary>Every action in display order (by group, then as listed).</summary>
        public static IReadOnlyList<ActionDef> All => DEFS;

        /// <summary>The definition of an action (null for <see cref="InputAction.None"/> or an unknown value).</summary>
        public static ActionDef Get(InputAction action)
        {
            int index = (int)action;
            return index > 0 && index < BY_ACTION.Length ? BY_ACTION[index] : null;
        }

        /// <summary>Finds an action by its stored id (case-insensitive); None when unknown.</summary>
        public static InputAction FromId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) { return InputAction.None; }
            return BY_ID.TryGetValue(id.Trim(), out InputAction action) ? action : InputAction.None;
        }

        // Exact names only (Enum.TryParse would also take numbers and comma lists)
        private static readonly Dictionary<string, InputAction> BY_ID = DEFS.ToDictionary(d => d.Id, d => d.Action, StringComparer.OrdinalIgnoreCase);

        /// <summary>The selection action for one of the three retained tools.</summary>
        public static InputAction GunAction(int index) => index switch
        {
            <= 0 => InputAction.Gun1,
            1 => InputAction.Gun2,
            _ => InputAction.Gun4
        };

        /// <summary>The go-to-bookmark action for bookmark 0–8.</summary>
        public static InputAction BookmarkAction(int index) => (InputAction)((int)InputAction.Bookmark1 + BimGo.NumericCompat.Clamp(index, 0, 8));

        /// <summary>The markup colour action for colour 0–4.</summary>
        public static InputAction MarkupColourAction(int index) => (InputAction)((int)InputAction.MarkupColour1 + BimGo.NumericCompat.Clamp(index, 0, 4));

        private static ActionDef[] BuildDefinitions()
        {
            var list = new List<ActionDef>(128);
            void Add(InputAction action, InputContext context, string label, ActionKind kind, params string[] keys) =>
                list.Add(new ActionDef(action, context, label, kind, Parse(keys), isFixed: false, everywhere: false));
            void Fixed(InputAction action, string label, ActionKind kind, bool everywhere, InputContext context, params string[] keys) =>
                list.Add(new ActionDef(action, context, label, kind, Parse(keys), isFixed: true, everywhere: everywhere));

            const ActionKind P = ActionKind.Press, R = ActionKind.Repeat, H = ActionKind.Hold;

            // General
            InputContext c = InputContext.General;
            Add(InputAction.Help, c, "Help on / off", P, "F1");
            Add(InputAction.Fullscreen, c, "Fullscreen", P, "F11");
            Add(InputAction.Screenshot, c, "Screenshot", P, "F12");
            Add(InputAction.HideUi, c, "Hide / show the UI", P, "U");
            Add(InputAction.Minimap, c, "Minimap", P, "Tab");
            Add(InputAction.Refresh, c, "Refresh from Revit (live)", P, "F5");
            Add(InputAction.Save, c, "Save", P, "Ctrl+S");
            Add(InputAction.SaveAs, c, "Save as", P, "Ctrl+Shift+S");
            Add(InputAction.RevitViewNew, c, "New Revit view from here (live)", P, "Shift+F5"); // Round X-E
            Add(InputAction.RevitViewUpdate, c, "Update Revit's active view to here (live)", P, "Alt+F5");

            c = InputContext.ClashSetup;
            Add(InputAction.SetupRename, c, "Rename selected Test / Set", P, "F2");
            Add(InputAction.SetupCopy, c, "Copy selected Test / Set configuration", P, "Ctrl+C");
            Add(InputAction.SetupPaste, c, "Paste Test / Set configuration as copy", P, "Ctrl+V");
            Add(InputAction.SetupDelete, c, "Delete selected Test / Set (twice)", P, "Delete");
            Add(InputAction.SetupContextMenu, c, "Selected Test / Set context menu", P, "Shift+F10", "Key0x5D");

            c = InputContext.Issues;
            Add(InputAction.IssuesCopy, c, "Copy focused issue / reply / selected issues", P, "Ctrl+C");
            Add(InputAction.IssuesDelete, c, "Delete focused issue / selected issues (confirm)", P, "Delete");
            Add(InputAction.IssuesContextMenu, c, "Focused issue / reply / selection context menu", P, "Shift+F10", "Key0x5D");

            // Movement
            c = InputContext.Movement;
            Add(InputAction.MoveForward, c, "Move forward", H, "W", "Up");
            Add(InputAction.MoveBack, c, "Move back", H, "S", "Down");
            Add(InputAction.MoveLeft, c, "Move left", H, "A", "Left");
            Add(InputAction.MoveRight, c, "Move right", H, "D", "Right");
            Add(InputAction.Run, c, "Run (hold)", H, "Shift");
            Add(InputAction.LevelUp, c, "Level up", P, "PageUp");
            Add(InputAction.LevelDown, c, "Level down", P, "PageDown");
            Add(InputAction.GoHome, c, "Go home", P, "H");
            Add(InputAction.SetHome, c, "Set home here", P, "Shift+H");
            Add(InputAction.FindRoom, c, "Find room", P, "Ctrl+F");
            Add(InputAction.LookUp, c, "Look up", H);
            Add(InputAction.LookDown, c, "Look down", H);
            Add(InputAction.LookLeft, c, "Look left", H);
            Add(InputAction.LookRight, c, "Look right", H);

            Add(InputAction.Jump, c, "Jump (flying: up)", H, "Space");
            Add(InputAction.Crouch, c, "Crouch (flying: down)", H, "Ctrl");
            Add(InputAction.Fly, c, "Fly / walk (no-clip)", P, "V");

            // Review tools
            c = InputContext.Guns;
            Add(InputAction.Gun1, c, "Tool 1: Scan", P, "1");
            Add(InputAction.Gun2, c, "Tool 2: Measure (again: next mode)", P, "2");
            Add(InputAction.Gun4, c, "Tool 4: Comment", P, "4");
            Add(InputAction.Unarmed, c, "Review tools idle / select tool", P, "0");
            Add(InputAction.GunPrimary, c, "Primary tool action", P, "LMB");
            Add(InputAction.GunSecondary, c, "Secondary tool action", P, "RMB");
            Add(InputAction.ClearMarkers, c, "Clear this tool's markers", P, "X");

            // Views and tools
            c = InputContext.Tools;
            Add(InputAction.AddBookmark, c, "Bookmark this view", P, "B");
            for (int i = 0; i < 9; i++) { Add(BookmarkAction(i), c, "Go to bookmark " + (i + 1), P, "Shift+" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); }
            Add(InputAction.Coordinates, c, "Coordinate readout", P, "L");
            Add(InputAction.Lights, c, "Artificial lights", P, "K");
            Add(InputAction.Shadows, c, "Shadows on / off", P, "O");
            Add(InputAction.SunPanel, c, "Sun panel", P, "Shift+O");
            Add(InputAction.SunEarlier, c, "Sun time −5 min", R, "[");
            Add(InputAction.SunEarlierFine, c, "Sun time −1 min", R, "Shift+[");
            Add(InputAction.SunLater, c, "Sun time +5 min", R, "]");
            Add(InputAction.SunLaterFine, c, "Sun time +1 min", R, "Shift+]");
            Add(InputAction.SectionBox, c, "Section box editor", P, "P");
            Add(InputAction.SectionPlane, c, "Cut at the aimed surface", P, "Shift+P");
            Add(InputAction.SectionClear, c, "Clear all cuts", P, "Ctrl+P");
            Add(InputAction.ClashMode, c, "Clash mode on / off (docked clash list)", P, "Y");
            Add(InputAction.GridsPanel, c, "Grids panel (also in clash mode)", P, "Shift+G");
            Add(InputAction.GridsCycle, c, "Grids: off / level underfoot / all levels (also in clash mode)", P, "C");
            Add(InputAction.ColourProfile, c, "Colour profile on / off (also in clash mode)", P, "Shift+C");
            Add(InputAction.FixtureProfile, c, "Light profile of the aimed fixture (dock)", P, "Ctrl+K"); // Round Y-C2
            Add(InputAction.RoomTags, c, "Room tags on / off (options: Find room → ROOM DATA)", P, "Shift+N"); // Round Z-A (N is the Measure gun's normal)

            // Gun keys (while that gun is selected)
            Add(InputAction.ScanSelectInRevit, InputContext.ScanGun, "Select in Revit (live)", P, "R");
            Add(InputAction.ScanHide, InputContext.ScanGun, "Hide the target", P, "I");
            Add(InputAction.ScanIsolate, InputContext.ScanGun, "Isolate its category (again: show all)", P, "Shift+I");
            Add(InputAction.ScanCopyInfo, InputContext.ScanGun, "Copy inspected element information", P, "Ctrl+C");
            Add(InputAction.MeasureNormal, InputContext.MeasureGun, "Normal projection (distance mode)", P, "N");
            Add(InputAction.MeasureShowAll, InputContext.MeasureGun, "Show / hide the saved measurements", P, "I"); // Round Y-A
            Add(InputAction.MeasureExport, InputContext.MeasureGun, "Export the measurements (CSV)", P, "E");
            Add(InputAction.MeasureCopyInfo, InputContext.MeasureGun, "Copy current measurement information", P, "Ctrl+C");
            Add(InputAction.CommentEdit, InputContext.CommentGun, "Edit the hovered comment", P, "E");
            // Markup editor
            c = InputContext.Markup;
            Add(InputAction.MarkupArrow, c, "Arrow", P, "A");
            Add(InputAction.MarkupBox, c, "Box", P, "R");
            Add(InputAction.MarkupEllipse, c, "Ellipse", P, "E");
            Add(InputAction.MarkupPen, c, "Pen", P, "P");
            Add(InputAction.MarkupText, c, "Text", P, "T");
            for (int i = 0; i < 5; i++) { Add(MarkupColourAction(i), c, "Colour " + (i + 1), P, (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); }
            Add(InputAction.MarkupUndo, c, "Undo", P, "Ctrl+Z");
            Add(InputAction.MarkupRedo, c, "Redo", P, "Ctrl+Y", "Ctrl+Shift+Z");
            Add(InputAction.MarkupSave, c, "Save the markup", P, "Enter");

            // Editors
            Add(InputAction.SectionFreeDrag, InputContext.SectionEditor, "Drag a handle without snapping (hold)", H, "Shift");
            Add(InputAction.SunPlay, InputContext.SunPanel, "Play / pause the day", P, "Space");

            // Clash mode (Round C-B: Y or MORE → CLASHES; the move keys fly, RMB-drag looks)
            c = InputContext.Clashes;
            Add(InputAction.ClashNext, c, "Next clash", R, ".");
            Add(InputAction.ClashPrevious, c, "Previous clash", R, ",");
            Add(InputAction.ClashFrame, c, "Go to the current clash again (re-frame)", P, "Enter");
            Add(InputAction.ClashStatusNew, c, "Status: new", P, "1");
            Add(InputAction.ClashStatusActive, c, "Status: active", P, "2");
            Add(InputAction.ClashStatusReviewed, c, "Status: reviewed", P, "3");
            Add(InputAction.ClashStatusApproved, c, "Status: approved", P, "4");
            Add(InputAction.ClashStatusResolved, c, "Status: resolved", P, "5");
            Add(InputAction.ClashSelectInRevit, c, "Show in Revit: the pair selected in a clash 3D view (live)", P, "R");
            Add(InputAction.ClashFlyUp, c, "Fly up (hold)", H, "Space", "E");
            Add(InputAction.ClashFlyDown, c, "Fly down (hold)", H, "Ctrl", "Q");
            Add(InputAction.ClashView, c, "Model view: ghost / wireframe / real / hidden", P, "G");
            Add(InputAction.ClashSectionToggle, c, "Section box on / off (on: around the current clash)", P, "B");
            Add(InputAction.ClashSelectAll, c, "Select all shown clashes (focus on them all) / clear", P, "Ctrl+A");
            Add(InputAction.ClashPictures, c, "Row pictures on / off", P, "P");
            Add(InputAction.ClashCopyInfo, c, "Copy current group / clash information", P, "Ctrl+C");
            Add(InputAction.ClashGroupRename, c, "Rename current clash group", P, "F2");
            Add(InputAction.ClashRowContextMenu, c, "Current group / clash row menu", P, "Shift+F10", "Key0x5D");
            Add(InputAction.ClashGroup, c, "Group the selected clashes", P, "Ctrl+G");
            Add(InputAction.ClashUngroup, c, "Ungroup the picked group / take the selected clashes out of their groups", P, "Ctrl+Shift+G");
            Add(InputAction.ClashPickPoints, c, "Pick points: click dots or rows to pick, then group them (again or Esc leaves)", P, "K"); // P-B

            // Settings panel
            Add(InputAction.MenuPreview, InputContext.PauseMenu, "Close the Settings panel", P, "Tab");

            // Fixed
            Fixed(InputAction.Back, "Back · cancel · stop", P, true, InputContext.Fixed, "Esc");
            Fixed(InputAction.CloseWindow, "Close the window", P, true, InputContext.Fixed, "Alt+F4");
            Fixed(InputAction.Click, "Menus, panels, handles, markup", P, false, InputContext.Fixed, "LMB");
            Fixed(InputAction.DragLook, "Look around (drag; section box)", H, false, InputContext.Fixed, "RMB");
            Fixed(InputAction.FineAdjust, "Finer slider and stepper changes (hold)", H, false, InputContext.Fixed, "Shift");
            Fixed(InputAction.OpenFile, "Open a file (start screen)", P, false, InputContext.Fixed, "Ctrl+O");
            return list.ToArray();
        }

        private static KeyChord[] Parse(string[] keys)
        {
            var chords = new KeyChord[keys.Length];
            for (int i = 0; i < keys.Length; i++) { chords[i] = KeyChord.Parse(keys[i]); }
            return chords;
        }

        private static ActionDef[] Index(ActionDef[] defs)
        {
            int max = 0;
            foreach (InputAction action in (InputAction[])Enum.GetValues(typeof(InputAction))) { max = Math.Max(max, (int)action); }
            var byAction = new ActionDef[max + 1];
            foreach (ActionDef def in defs) { byAction[(int)def.Action] = def; }
            return byAction;
        }

        #endregion

        /// <summary>Whether an action is available in the clash review controls.</summary>
        public static bool ReviewAction(InputAction action) => action switch
        {
            InputAction.RevitViewNew or InputAction.RevitViewUpdate
            or InputAction.Lights or InputAction.Shadows or InputAction.SunPanel or InputAction.SunEarlier or InputAction.SunEarlierFine
            or InputAction.SunLater or InputAction.SunLaterFine or InputAction.FixtureProfile
            or InputAction.SunPlay => false,
            _ => true
        };

        #region Groups

        /// <summary>Groups in display order.</summary>
        public static readonly InputContext[] CONTEXT_ORDER =
        {
            InputContext.General, InputContext.Movement, InputContext.Guns, InputContext.Tools,
            InputContext.ScanGun, InputContext.MeasureGun, InputContext.CommentGun,
            InputContext.Markup, InputContext.SectionEditor, InputContext.SunPanel,
            InputContext.Clashes, InputContext.ClashSetup, InputContext.Issues, InputContext.PauseMenu, InputContext.Fixed
        };

        /// <summary>A group's heading.</summary>
        public static string ContextName(InputContext context) => context switch
        {
            InputContext.General => "General",
            InputContext.Movement => "Movement",
            InputContext.Guns => "Review tools",
            InputContext.Tools => "Views and tools",
            InputContext.ScanGun => "Scan tool",
            InputContext.MeasureGun => "Measure tool",
            InputContext.CommentGun => "Comment tool",
            InputContext.Markup => "Markup editor",
            InputContext.SectionEditor => "Section box editor",
            InputContext.SunPanel => "Sun panel",
            InputContext.Clashes => "Clash mode",
            InputContext.ClashSetup => "Clash Tests and Sets",
            InputContext.Issues => "Issues list and details",
            InputContext.PauseMenu => "Settings panel",
            _ => "Fixed (not rebindable)"
        };

        /// <summary>A group's one-line note (what else is live there), or null.</summary>
        public static string ContextNote(InputContext context) => context switch
        {
            InputContext.ScanGun or InputContext.MeasureGun or InputContext.CommentGun
                => "While the tool is selected (movement keys remain active).",
            InputContext.Markup => "After a comment's picture is taken. Text typing keeps Enter / Backspace / Esc.",
            InputContext.SectionEditor => "The section box key or Esc closes it; clear all cuts still works.",
            InputContext.SunPanel => "Shadows / sun panel or Esc closes it; the sun time keys work.",
            InputContext.Clashes => "Clash detection's docked list (the clash mode key or Esc leaves): RMB orbits, MMB pans, the wheel zooms off the dock and scrolls the list over it.",
            InputContext.ClashSetup => "Only while a Test / Set is selected in its setup panel, outside text editing, dialogs and menus. Conflicting setup shortcuts are suppressed; resolve red conflicts in CONTROLS. Paste accepts configurations copied in the same model/session only.",
            InputContext.Issues => "The paused Issues list/detail panel, outside editors, dialogs and menus. Commands target the detail record, a filtered list anchor or explicit selection; no hovered/implicit first-row target. Delete keeps its existing arming or selected-issues confirmation. Conflicts are suppressed; resolve red bindings in CONTROLS. These are not reply-edit or markup commands.",
            InputContext.Movement => "Desktop review: WASD moves freely, RMB orbits, MMB pans and the wheel zooms; MORE → FIT VIEW frames the model.",
            InputContext.PauseMenu => "While the Settings panel is open.",
            InputContext.Fixed => "Text boxes also keep Enter, Tab, Backspace, ↑ / ↓, Ctrl+V and Esc.",
            _ => null
        };

        #endregion

        #region Situations

        // Situation names (the app finds the one it is in by these: GameSession.CurrentSituation)
        public const string SIT_WALKING = "Walking";
        public const string SIT_SCAN = "Walking with the Scan gun";
        public const string SIT_MEASURE = "Walking with the Measure gun";
        public const string SIT_COMMENT = "Walking with the Comment gun";
        public const string SIT_MARKUP = "Markup editor";
        public const string SIT_SECTION = "Section box editor";
        public const string SIT_SUN_PANEL = "Sun panel";
        public const string SIT_CLASHES = "Clash mode";
        public const string SIT_GRIDS = "Grids panel";
        public const string SIT_START = "Start screen";
        public const string SIT_PAUSE = "Viewer panels";
        public const string SIT_SETTINGS = "Settings panel";
        public const string SIT_CLASH_SETUP = "Selected clash Test / Set";
        public const string SIT_ISSUES = "Issues list / detail";
        public const string SIT_FIXTURE = "Fixture light profile";

        /// <summary>
        /// Every state of the app and what can fire in it. Mirrors <c>GameSession.UpdateFrame</c>: change both together.
        /// </summary>
        public static readonly InputSituation[] Situations = BuildSituations();

        /// <summary>A situation by name (null when unknown).</summary>
        public static InputSituation Situation(string name)
        {
            foreach (InputSituation situation in Situations)
            {
                if (string.Equals(situation.Name, name, StringComparison.Ordinal)) { return situation; }
            }
            return null;
        }

        /// <summary>
        /// A live conflict for the pressed setup binding, or None. Callers must not execute/consume
        /// the setup command on conflict: existing global overrides retain their normal routing.
        /// </summary>
        public static InputAction SetupCommandConflict(KeyMap map, InputAction action, IKeyState state)
        {
            if (Get(action)?.Context != InputContext.ClashSetup) { return InputAction.None; }
            return PressedCommandConflict(map, action, state, SIT_CLASH_SETUP);
        }

        /// <summary>A conflict on the pressed command's slot in the named active situation; unrelated contexts are ignored.</summary>
        public static InputAction PressedCommandConflict(KeyMap map, InputAction action, IKeyState state, string situationName)
        {
            int slot = map.PressedSlot(action, state);
            if (slot < 0) { return InputAction.None; }
            InputSituation situation = Situation(situationName);
            if (situation == null || !situation.Contains(action)) { return InputAction.None; }
            foreach (BindingClash clash in map.FindClashes(action, map.Get(action, slot)))
            {
                if (situation.Contains(clash.Action) && map.Pressed(clash.Action, state)) { return clash.Action; }
            }
            return InputAction.None;
        }

        private static InputSituation[] BuildSituations()
        {
            InputContext[] walking = { InputContext.General, InputContext.Movement, InputContext.Guns, InputContext.Tools };
            InputContext[] With(InputContext gun) => walking.Append(gun).ToArray();
            InputAction[] sunTime = { InputAction.SunEarlier, InputAction.SunEarlierFine, InputAction.SunLater, InputAction.SunLaterFine };
            InputAction[] Join(InputAction[] a, params InputAction[] b) => a.Concat(b).ToArray();

            // F1 rows (polish round P-B): most used first
            static HelpEntry H(string label, params InputAction[] actions) => new(label, null, actions);
            static HelpEntry HK(string label, string keyText, params InputAction[] actions) => new(label, keyText, actions);
            HelpEntry move = H("Move", InputAction.MoveForward, InputAction.MoveLeft, InputAction.MoveBack, InputAction.MoveRight);
            HelpEntry look = HK("Look", "MOUSE", InputAction.LookUp, InputAction.LookDown, InputAction.LookLeft, InputAction.LookRight);
            HelpEntry dragLook = H("Look (drag)", InputAction.DragLook);
            HelpEntry reviewCamera = HK("Orbit · pan · zoom", "RMB · MMB · wheel");
            HelpEntry click = H("Click", InputAction.Click);
            HelpEntry sunTimeRow = H("Sun time −/+ 5 min", InputAction.SunEarlier, InputAction.SunLater);
            HelpEntry sunFineRow = H("Sun time −/+ 1 min", InputAction.SunEarlierFine, InputAction.SunLaterFine);
            HelpEntry fine = H("Finer slider steps (hold)", InputAction.FineAdjust);

            // Walking: the movement and gun rows, the gun's own rows, then views and tools (cut to 16)
            HelpEntry[] Walk(params HelpEntry[] gunRows)
            {
                var rows = new List<HelpEntry>
                {
                    move,
                    reviewCamera,
                    H("Run", InputAction.Run),
                    H("Level up · down", InputAction.LevelUp, InputAction.LevelDown),
                    H("Primary · secondary tool action", InputAction.GunPrimary, InputAction.GunSecondary),
                    H("Esc · cancel tool · back · stop", InputAction.Back),
                    H("Select review tool", InputAction.Gun1, InputAction.Gun2, InputAction.Gun4)
                };
                rows.AddRange(gunRows);
                rows.AddRange(new[]
                {
                    H("Bookmark this view", InputAction.AddBookmark),
                    H("Shadows · sun panel", InputAction.Shadows, InputAction.SunPanel),
                    sunTimeRow,
                    H("Section box", InputAction.SectionBox),
                    H("Clash mode", InputAction.ClashMode),
                    H("Grids · colour profile · room tags", InputAction.GridsCycle, InputAction.ColourProfile, InputAction.RoomTags),
                    H("Minimap · hide the UI", InputAction.Minimap, InputAction.HideUi),
                    H("Go home · go to bookmark", InputAction.GoHome, InputAction.Bookmark1, InputAction.Bookmark2, InputAction.Bookmark3,
                        InputAction.Bookmark4, InputAction.Bookmark5, InputAction.Bookmark6, InputAction.Bookmark7, InputAction.Bookmark8, InputAction.Bookmark9)
                });
                return rows.Take(16).ToArray();
            }

            HelpEntry[] clashHelp =
            {
                H("Previous · next clash", InputAction.ClashPrevious, InputAction.ClashNext),
                H("Go to it again", InputAction.ClashFrame),
                H("Status 1–5", InputAction.ClashStatusNew, InputAction.ClashStatusActive, InputAction.ClashStatusReviewed,
                    InputAction.ClashStatusApproved, InputAction.ClashStatusResolved),
                H("Move around model", InputAction.MoveForward, InputAction.MoveLeft, InputAction.MoveBack, InputAction.MoveRight),
                H("Fly up · down", InputAction.ClashFlyUp, InputAction.ClashFlyDown),
                reviewCamera,
                H("Model view · section box", InputAction.ClashView, InputAction.ClashSectionToggle),
                H("Show in Revit", InputAction.ClashSelectInRevit),
                H("Select all shown", InputAction.ClashSelectAll),
                H("Group · ungroup", InputAction.ClashGroup, InputAction.ClashUngroup),
                H("Pick points", InputAction.ClashPickPoints),
                H("Copy info · rename group · row menu", InputAction.ClashCopyInfo, InputAction.ClashGroupRename, InputAction.ClashRowContextMenu),
                H("Grids · colour profile", InputAction.GridsCycle, InputAction.ColourProfile),
                H("Grids panel", InputAction.GridsPanel),
                H("Leave clash mode", InputAction.ClashMode),
                click
            };

            return new[]
            {
                new InputSituation(SIT_WALKING, walking, Array.Empty<InputAction>(), Walk()),
                new InputSituation(SIT_SCAN, With(InputContext.ScanGun), Array.Empty<InputAction>(), Walk(
                    H("Hide · isolate its category", InputAction.ScanHide, InputAction.ScanIsolate),
                    H("Select in Revit (live)", InputAction.ScanSelectInRevit),
                    H("Copy inspected element information", InputAction.ScanCopyInfo))),
                new InputSituation(SIT_MEASURE, With(InputContext.MeasureGun), Array.Empty<InputAction>(), Walk(
                    H("Measure mode (also in INSPECT)", InputAction.Gun2),
                    H("Normal projection", InputAction.MeasureNormal),
                    H("Show / hide saved · export CSV", InputAction.MeasureShowAll, InputAction.MeasureExport),
                    H("Copy current measurement information", InputAction.MeasureCopyInfo),
                    H("Delete all (twice)", InputAction.ClearMarkers))),
                new InputSituation(SIT_COMMENT, With(InputContext.CommentGun), Array.Empty<InputAction>(), Walk(
                    H("Edit the hovered comment", InputAction.CommentEdit))),
                new InputSituation(SIT_MARKUP, new[] { InputContext.Markup }, Join(Array.Empty<InputAction>(), InputAction.Fullscreen, InputAction.Click), new[]
                {
                    H("Arrow · box · ellipse · pen · text", InputAction.MarkupArrow, InputAction.MarkupBox, InputAction.MarkupEllipse,
                        InputAction.MarkupPen, InputAction.MarkupText),
                    H("Colours", InputAction.MarkupColour1, InputAction.MarkupColour2, InputAction.MarkupColour3, InputAction.MarkupColour4,
                        InputAction.MarkupColour5),
                    H("Undo · redo", InputAction.MarkupUndo, InputAction.MarkupRedo),
                    H("Save the markup", InputAction.MarkupSave),
                    click
                }),
                new InputSituation(SIT_SECTION, new[] { InputContext.SectionEditor }, Join(Array.Empty<InputAction>(),
                    InputAction.SectionBox, InputAction.SectionClear, InputAction.Fullscreen, InputAction.Screenshot, InputAction.Click, InputAction.DragLook), new[]
                {
                    H("Drag a handle", InputAction.Click),
                    H("Without snapping (hold)", InputAction.SectionFreeDrag),
                    dragLook,
                    H("Clear all cuts", InputAction.SectionClear),
                    H("Close the editor", InputAction.SectionBox)
                }),
                new InputSituation(SIT_SUN_PANEL, new[] { InputContext.SunPanel },
                    Join(sunTime, InputAction.Shadows, InputAction.SunPanel, InputAction.Fullscreen, InputAction.Click, InputAction.FineAdjust), new[]
                {
                    H("Play / pause the day", InputAction.SunPlay),
                    sunTimeRow,
                    sunFineRow,
                    H("Shadows on / off", InputAction.Shadows),
                    fine,
                    H("Close the sun panel", InputAction.SunPanel),
                    click
                }),
                new InputSituation(SIT_CLASHES, new[] { InputContext.Clashes }, Join(Array.Empty<InputAction>(),
                    InputAction.MoveForward, InputAction.MoveBack, InputAction.MoveLeft, InputAction.MoveRight, InputAction.Run,
                    InputAction.ClashMode, InputAction.Help, InputAction.HideUi, InputAction.Fullscreen, InputAction.Screenshot,
                    InputAction.Click, InputAction.DragLook, InputAction.GridsPanel, InputAction.GridsCycle, InputAction.ColourProfile), clashHelp),
                new InputSituation(SIT_GRIDS, Array.Empty<InputContext>(), Join(Array.Empty<InputAction>(),
                    InputAction.GridsPanel, InputAction.GridsCycle, InputAction.Fullscreen, InputAction.Click, InputAction.FineAdjust), new[]
                {
                    H("Grids: off / underfoot / all", InputAction.GridsCycle),
                    fine,
                    H("Close the grids panel", InputAction.GridsPanel),
                    click
                }),

                // Round Y-C2: the aimed fixture's light profile dock (the player stands still, like the grids panel)
                new InputSituation(SIT_FIXTURE, Array.Empty<InputContext>(), Join(Array.Empty<InputAction>(),
                    InputAction.FixtureProfile, InputAction.Fullscreen, InputAction.Click), new[]
                {
                    H("Close the fixture dock", InputAction.FixtureProfile),
                    click
                }),
                new InputSituation(SIT_START, Array.Empty<InputContext>(), Join(Array.Empty<InputAction>(), InputAction.OpenFile, InputAction.Click), new[]
                {
                    H("Open a file", InputAction.OpenFile),
                    click
                }),
                new InputSituation(SIT_PAUSE, Array.Empty<InputContext>(), Join(Array.Empty<InputAction>(),
                    InputAction.Help, InputAction.Fullscreen, InputAction.Screenshot, InputAction.Refresh, InputAction.Save, InputAction.SaveAs,
                     InputAction.RevitViewNew, InputAction.RevitViewUpdate, InputAction.Click), new[]
                {
                    click,
                    H("Save · save as", InputAction.Save, InputAction.SaveAs),
                    H("Refresh from Revit (live)", InputAction.Refresh),
                    H("New Revit view · update Revit's view (live)", InputAction.RevitViewNew, InputAction.RevitViewUpdate)
                }),
                new InputSituation(SIT_CLASH_SETUP, new[] { InputContext.ClashSetup }, Join(Array.Empty<InputAction>(),
                    InputAction.Help, InputAction.Fullscreen, InputAction.Screenshot, InputAction.Refresh, InputAction.Save, InputAction.SaveAs,
                     InputAction.RevitViewNew, InputAction.RevitViewUpdate, InputAction.Click), new[]
                {
                    H("Rename selected Test / Set", InputAction.SetupRename),
                    H("Copy configuration · paste as copy", InputAction.SetupCopy, InputAction.SetupPaste),
                    H("Delete selected Test / Set (twice)", InputAction.SetupDelete),
                    H("Selected Test / Set menu", InputAction.SetupContextMenu),
                    click,
                    H("Save · save as", InputAction.Save, InputAction.SaveAs),
                    H("Refresh from Revit (live)", InputAction.Refresh),
                    H("Screenshot", InputAction.Screenshot)
                }),
                new InputSituation(SIT_SETTINGS, new[] { InputContext.PauseMenu }, Join(Array.Empty<InputAction>(),
                    InputAction.MenuPreview, InputAction.Help, InputAction.Fullscreen, InputAction.Screenshot, InputAction.Save, InputAction.SaveAs,
                    InputAction.Click), new[]
                {
                    click,
                    H("Close Settings", InputAction.MenuPreview),
                    H("Save · save as", InputAction.Save, InputAction.SaveAs)
                }),
                new InputSituation(SIT_ISSUES, new[] { InputContext.Issues }, Join(Array.Empty<InputAction>(),
                    InputAction.Help, InputAction.Fullscreen, InputAction.Screenshot, InputAction.Refresh, InputAction.Save, InputAction.SaveAs,
                     InputAction.RevitViewNew, InputAction.RevitViewUpdate, InputAction.Click), new[]
                {
                    H("Copy focused issue / reply / selected issues", InputAction.IssuesCopy),
                    H("Delete focused / selected (confirm)", InputAction.IssuesDelete),
                    H("Focused issue / reply / selection menu", InputAction.IssuesContextMenu),
                    click,
                    H("Save · save as", InputAction.Save, InputAction.SaveAs),
                    H("Refresh from Revit (live)", InputAction.Refresh),
                    H("Screenshot", InputAction.Screenshot)
                }),

            };
        }

        #region Defaults versions

        /// <summary>
        /// The controls defaults version. 0: the defaults up to P-A2; 1: P-B's hotkey review; 2–4: retired feature
        /// controls; 5: Round X-E's
        /// Revit views from here (RevitViewNew, RevitViewUpdate); 6: Round Y-A's saved measurements (MeasureShowAll, MeasureExport); 7: Round Y-C2's
        /// fixture light profile dock (FixtureProfile); 8: Round Z-A's room tags (RoomTags); 9: retired feature;
        /// 10: selected clash Test / Set commands; 11: group / result information, group rename and row menus;
        /// 12: Issues copy, delete and context menu; 13: Scan and Measure panel copy. Raise it when a default changes and add the changes to
        /// <see cref="DefaultsChanges"/> (ControlsTests checks the table against the defaults).
        /// </summary>
        public const int DEFAULTS_VERSION = 13;

        /// <summary>Every default that changed, by version (oldest first). <c>Was</c>: the old binding ("none" for none).</summary>
        public static readonly DefaultsChange[] DefaultsChanges =
        {
            // Version 1 (P-B): pick points on K
            new(1, InputAction.ClashPickPoints, true, null),
            // Version 5 (Round X-E): a new Revit view from here, or Revit's active view updated to here
            new(5, InputAction.RevitViewNew, true, null),
            new(5, InputAction.RevitViewUpdate, true, null),

            // Version 6 (Round Y-A): the Measure gun's saved measurements: show / hide, export CSV
            new(6, InputAction.MeasureShowAll, true, null),
            new(6, InputAction.MeasureExport, true, null),

            // Version 7 (Round Y-C2): Ctrl+K opens the aimed fixture's light profile dock
            new(7, InputAction.FixtureProfile, true, null),

            // Version 8 (Round Z-A): Shift+N shows / hides the floating room tags
            new(8, InputAction.RoomTags, true, null),

            // Version 10: contextual Test / Set commands (existing overrides remain untouched)
            new(10, InputAction.SetupRename, true, null),
            new(10, InputAction.SetupCopy, true, null),
            new(10, InputAction.SetupPaste, true, null),
            new(10, InputAction.SetupDelete, true, null),
            new(10, InputAction.SetupContextMenu, true, null),

            // Version 11: contextual group / result row commands
            new(11, InputAction.ClashCopyInfo, true, null),
            new(11, InputAction.ClashGroupRename, true, null),
            new(11, InputAction.ClashRowContextMenu, true, null),

            // Version 12: Issues list/detail commands (not text-field/reply editing)
            new(12, InputAction.IssuesCopy, true, null),
            new(12, InputAction.IssuesDelete, true, null),
            new(12, InputAction.IssuesContextMenu, true, null),

            // Version 13: read-only Inspect / Measure panel copy
            new(13, InputAction.ScanCopyInfo, true, null),
            new(13, InputAction.MeasureCopyInfo, true, null)
        };

        /// <summary>The changes made after a version the user saw (empty when it is current or newer).</summary>
        public static List<DefaultsChange> ChangesSince(int seenVersion)
        {
            var changes = new List<DefaultsChange>();
            foreach (DefaultsChange change in DefaultsChanges)
            {
                if (change.Version > seenVersion) { changes.Add(change); }
            }
            return changes;
        }

        #endregion

        // a and b can fire in the same situation (built once)
        private static readonly bool[,] TOGETHER = BuildTogether();

        private static bool[,] BuildTogether()
        {
            int n = BY_ACTION.Length;
            var together = new bool[n, n];
            var members = new List<int>(n);
            foreach (InputSituation situation in Situations)
            {
                members.Clear();
                for (int a = 1; a < n; a++)
                {
                    if (BY_ACTION[a] != null && situation.Contains((InputAction)a)) { members.Add(a); }
                }
                foreach (int a in members)
                {
                    foreach (int b in members) { together[a, b] = true; }
                }
            }
            return together;
        }

        /// <summary>True when the two actions can fire in the same situation (an action is always live with itself).</summary>
        public static bool LiveTogether(InputAction a, InputAction b)
        {
            int ia = (int)a, ib = (int)b;
            if (ia <= 0 || ib <= 0 || ia >= BY_ACTION.Length || ib >= BY_ACTION.Length) { return false; }
            return ia == ib || TOGETHER[ia, ib];
        }

        #endregion
    }
}
