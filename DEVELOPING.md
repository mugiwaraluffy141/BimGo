# Developing BimGo

How BimGo is built: conventions, the code layout, how each part works, the `.bimgo` format, the live session protocol, known limitations and the roadmap. The user-facing overview and the controls are in [README.md](README.md); every build is listed in [HISTORY.md](HISTORY.md), and each round's handoff and build notes (the full detail behind this page) are in `ai/<yymmdd><letter>_<topic>/`.

## For AI assistants (e.g. Claude)

1. **Read first:** the latest round's handoff and build notes in `ai/` (newest folder last; `0_…` brief or handoff, then numbered build notes), then this file and the README. These docs are the source of truth for what is built; HISTORY.md lists every round and its folder.
2. **Gavin's working copy is the source of truth.** Ask whether it changed (or for a fresh zip with his compile fixes) before editing. Claude usually can't compile here (no .NET SDK, no Revit API): say so in the build notes and list the APIs to verify.
3. **Keep the docs current:** [Open build](#open-build) here holds only the open build's *to verify* entry (once Gavin confirms a build it goes; its notes stay in `ai/`); limitations and roadmap below; a row in HISTORY.md per build; the README's feature list and the **user guide pages in `docs/`** when something user-visible changes (new pictures: a placeholder in `docs/images/` and a row in its README, for Gavin to capture). Write the round's notes in `ai/`. Zip the repo minus `bin/`, `obj/`, `.vs/`, `artifacts/`.
4. **Code style:** readable and robust over clever; XML doc headers; explicit types where clearer; nullable off. **No per-frame allocations** in the app. **No exceptions reach the user:** log with `Utilities.Log_Utils.Write`, show a toast or dialog; errors use `Toast(…, important: true)` (they show even with the UI hidden). Shared helpers go in Core `Utilities/` (e.g. `FileNames.Safe`).
5. **Dependencies: own what differentiates BimGo, rent commodity plumbing.**
   - Own: renderer, shadows, picking, navigation, UI look, `.bimgo` format, Revit bridge, live review protocol, window / keyboard and mouse input (`Platform/`, `Native/Win32.cs`, `Native/Wgl.cs`), audio and font atlas.
   - Rent: OpenGL bindings (Silk.NET behind the `Native/Gl.cs` facade; renderer code calls `Gl.Xxx` with `uint` constants; add new calls as facade wrappers).
   - **BimGo.Revit stays package-free** (it loads inside Revit). Revit API references are HintPaths to the installed Revit.
   - Any new package needs Gavin's explicit yes, a permissive licence, a pinned version, a line in [Dependencies](#dependencies) and in `THIRD-PARTY-NOTICES.txt` (how it was procured and its licence). No UI toolkits. Ask before adding folders.
6. **Project boundaries:** **Core** has no Revit, GL or UI code. **App** never references the Revit API. **Revit** is the only project touching the Revit API, through commands, extraction, `Bridge/` and the live dispatcher on Revit's thread; `Live/SessionHost.cs` does file I/O. The walkthrough reads snapshots: file sources are read-only, and live-session requests are limited to review, refresh, view creation/update and comment markers.
7. **Model sources:** `FileModelSource` is the read-only source for standalone snapshots. `LiveSessionSource` pumps live review messages and implements `ILiveLink`; `GameSession` uses the source to expose the capabilities available for that session.
8. **Compatibility:** `.bimgo` `formatVersion` stays 1 and the live protocol stays 1: only additive, optional fields and entries (a missing field reads as its default). Settings are clamped on load (`LaunchSettings.Sanitise`). Nothing has shipped yet, so there are no migrations of older files or folders: don't add any before v1.
9. **Tests:** `tests/BimGo.Core.Tests` (MSTest 4: `Assert.ThrowsExactly`, not `ThrowsException`). Run after any Core change. `tests/BimGo.App.Tests` source-links review input/editor/clipboard helpers on Windows without starting the viewer, OpenGL or Revit; native-control tests use STA threads. Run with `dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj -c Release`. Native control tests do not replace full focus/IME/DPI acceptance; see `docs/plans/review-workflow-usability-validation.md`.
10. **GLSL check without a GPU:** pull the shader strings out of `Rendering/Shaders.cs`, swap `#version 330 core` for `#version 300 es` + precision lines, compile and link in headless WebGL2 (Playwright + the pre-installed Chromium, SwiftShader); give every sampler its own texture unit in a test.
11. **Revit template conventions:** commands in `Commands/Cmds_<Group>.cs` as `Cmd_<Button>`; extensions in `Extensions/TypeName_Ext.cs`; tooltips and icons resolve from the command's base name (`BimGo_Launch`, `BimGo_Export`).
12. **Name clashes:** WPF, WinForms and Revit `DB` / `UI` are global usings in BimGo.Revit; WinForms + System.Drawing are global in BimGo.App. Avoid unqualified `Color`, `Point`, `Plane`, `View`, `Panel`, `CheckBox`, `TextBox`, `TaskDialog` (use the `DB.`, `UI.`, `SD.`, `Wpf.`, `Win.`, `WinForms` aliases). `GameSession` is huge: before adding a type used inside it, check no member has that name.
13. **Keys are actions:** a new key is a new `InputAction` in Core `Scene/InputCatalog.cs` (group, label, kind, default keys; ids are stored in settings, never rename one), read with `input.Pressed / PressedOrRepeated / Down(InputAction.X)`, never raw keys (those are for text boxes only). Every unmodified letter is taken somewhere: list the defaults across all situations before picking one. If an action is live somewhere new, update `InputCatalog.Situations` to match `GameSession.UpdateFrame`. Text naming a key comes from `Hotkeys.Label` (toasts) or a cached `KeyHint` (panels drawn every frame). The Core tests check the defaults for clashes and regenerate the tables in `docs/controls.md`.
14. **Default keys and F1 rows:** changing a default (or adding an action with one) raises `InputCatalog.DEFAULTS_VERSION` and adds rows to `InputCatalog.DefaultsChanges` (checked against the frozen version-0 snapshot by `ControlsTests`); users get a one-time toast and NEW / CHANGED tags. Every `InputSituation` has its F1 rows (most used first, at most 16, only actions live there) and a `SIT_` name; keep `GameSession.CurrentSituation()` in `GameSession.Input.cs` aligned with `UpdateFrame`.
15. **Big panels use the panel shell** (`Game/GameSession.PanelShell.cs`): `BeginPanel` → body with `ScrollRegion`s (`BeginScroll` / `EndScroll`, draw only `VisibleRows`) → `FooterAction`s → `EndPanel`. Spacing comes from the `UiTheme` tokens, not new magic numbers. Esc / B / ← BACK go one level back through `PanelBack`. Anything drawn inside a scroll region is clipped (`UiBatch.PushClip`) and `Hover` ignores the clipped part.
16. **Docks and HUD columns:** cursor-mode panels are docks in the right-hand column: `BeginDock` → `BeginDockBody` / `EndDockBody` (no `return` between them without the clip popping) → `EndDock` (returns `DOCK_*`); set the dock's click-blocking rectangle from `DockFrame.Rect`; dialogs run after `EndDock`. The left HUD column is `BuildInfoColumn`.
17. **UI text** uses the font atlas: Latin-1 plus a few extra symbols (`FontAtlas.EXTRA`); check new strings against it. UI text names features, never round or build names.
18. **Revit API notes:** non-user-modifiable shared parameters can't be set; values set on a new adaptive instance may read back empty until `Regenerate()`; `ElementOnPhaseStatus` has no `NotApplicable` (use `None`); `Autodesk.Revit.Exceptions.FileArgumentException` doesn't exist.

## Overview

| Item | Decision |
|---|---|
| Solution | `src/BimGo.sln`: **BimGo.Core** (net8.0), **BimGo.App** (net8.0-windows, `BimGo.exe`), **BimGo.Revit** (Revit 2025 / 2026 on net8.0-windows, 2027 on net10.0-windows). Version **1.0.0** on all three; publisher Aussie BIM Guru |
| Renderer | OpenGL 4.1 core (falls back to 3.3), GLSL 330, Win32 window |
| File format | `.bimgo`: ZIP of JSON metadata, binary geometry and optional parts ([below](#the-bimgo-format-version-1)) |
| Live link | One watched folder per document (`%LocalAppData%\BimGo\Sessions\<id>\`): JSON message files both ways, heartbeats, `.bimgo` snapshots for geometry; one `ExternalEvent` runs all Revit-side work ([below](#the-live-session-protocol-version-1)) |
| Model folder | Live sessions keep their data in `%LocalAppData%\BimGo\Models\<title>_<hash>\` (key: cloud GUID → central path → local path), because models are often in the cloud or read-only. Options → Player can mirror it beside the model (newer files there are taken at each Go) |
| Install | One per-user setup (Inno Setup, no admin, no auto-update, not code-signed for 1.0): the self-contained app in `%LocalAppData%\Programs\BimGo\` (where every Revit year's add-in looks for `BimGo.exe`) and BimGo for Revit as a per-user Autodesk bundle (`%AppData%\Autodesk\ApplicationPlugins\BimGo.bundle\`). The app owns the `.bimgo` association and Start-menu shortcut (`--register` / `--unregister`). Builds produce artifacts only by default; explicit `-p:DeployBimGoLocally=true` deploys the self-contained viewer and selected Revit add-in configuration. Debug viewer deployment retains `BimGo.pdb` for debugging; add-in deployment behavior is unchanged. Version and publisher: `src/Directory.Build.props` |
| What loads | Category ticks (Options → Categories), or **active view only** (off by default: the view decides everything). Helper geometry (IES cones, clearance zones by subcategory keyword) left out by default. **Linked models** none by default, ticked per instance, read-only |
| Quality profiles | Basic / Medium / Realistic; any manual change reads CUSTOM |

## Project structure

```
src/
├── BimGo.Core/          # net8.0: no Revit, no GL, no UI
│   ├── Scene/           #   SceneData, CategoryCatalog, LaunchSettings, QualityProfiles, ModelInfo, LinkInfo, SiteCoordinates,
│   │                    #   SolarPosition, LunarPosition, LightingData, LightProfiles (IES), MaterialData,
│   │                    #   TextureSearch, ProxyCatalog, TextureOverrides, Units, MeasureMath, RoomData,
│   │                    #   InputCatalog (actions + default keys), KeyChord, KeyMap,
│   │                    #   AppearanceProfiles (colour profiles), GrassField, OcclusionState, Places,
│   │                    #   GridData (GridLayout), SectionCut, ReflectivePlanes
│   ├── Clashes/         #   ClashModels, SearchSets, ClashGeometry, ClashEngine, ClashTree, ClashMerge, ClashFiles,
│   │                    #   ClashSetupFiles, ClashGroups, ClashReports
│   ├── Sources/         #   IModelSource, FileModelSource
│   ├── Live/            #   LiveProtocol, FolderChannel, LiveSessions, LiveSessionSource, RevitViews, CommentMarkers
│   ├── Format/          #   BimGoFormat, BimGoReader / Writer, DTOs, BimGoDocument, BCF, sidecar files, ModelFolders,
│   │                    #   LightProfileModels
│   └── Utilities/       #   Log_Utils, OperationProgress, FileNames
├── BimGo.App/           # BimGo.exe and the engine
│   ├── Program.cs · Shell/        # entry, arguments, single instance + inbox, home screen, recent files, file association, shortcuts
│   ├── Game/            #   GameSession, split into partials for rendering, menu, document, input, controls, live review,
│   │                    #   comments, bookmarks, screenshots, sun, lights, materials, visibility, section, profiles,
│   │                    #   grids, rooms, markers and panel shell; CommentStore, BookmarkStore
│   ├── Game/Clashes/    #   GameSession.Clashes, ClashPanel, ClashMode, ClashDock, ClashPictures, ClashSelection, ClashSetup,
│   │                    #   ClashGroups, ClashTools, ClashReport
│   ├── Game/Guns/       #   Shared review-tool base, Scan, Measure, Comment, icons
│   ├── Rendering/       #   SceneRenderer (+partials per pass), SceneBatches, ShadowMaps, LightShadows, ScreenEffects,
│   │                    #   ArtificialLighting, SunLighting, MaterialTextures, ProxyPack, ReflectionProbes, GridOverlay,
│   │                    #   Shaders, UI (UiBatch, UiFont), Overlay3D
│   ├── Physics/         #   Bvh (static), CharacterController
│   └── Platform/ (GameWindow, InputState, Hotkeys, KeyHint, FileDialogs) Native/ Audio/ Resources/
└── BimGo.Revit/         # the add-in
    ├── Application.cs · Commands/Cmds_BimGo.cs   # ribbon: Go, Export .bimgo, Live (status), Comment markers, New / Update view
    ├── Extraction/      #   SceneExtractor (+partials), TextureLocator, MaterialScan, ReflectivityReader, LinkResolver,
    │                    #   CategoryResolver, ParameterScanner, PhaseResolver, ViewScope, ModelFolderResolver
    ├── Live/            #   SessionHost (folder, heartbeat, snapshots), LiveDispatcher (ExternalEvent, document events, ribbon)
    ├── Bridge/          #   MarkerSync
    ├── Forms/           #   OptionsWindow (Load, Categories, Geometry, Materials, Links, Parameters, Player), TextureReviewWindow,
    │                    #   ProgressWindow
    └── Extensions/ General/ Utilities/ Resources/ (icons, the comment marker family)
tests/BimGo.Core.Tests/  # MSTest, Core only (format round-trips, sun, settings, live channel, model folders,
                         #   lighting, materials, clashes, profiles, controls; regenerates docs/controls.md)
tests/BimGo.App.Tests/   # Windows review input/editor/clipboard tests, Core data types and source-linked App helpers
tools/revit/             # BimGo_SharedParameters.txt (the comment marker family's parameters)
docs/                    # the user guide (GitHub-rendered pages), controls.md (generated tables), releasing.md, images/
installer/               # BimGo.iss (Inno Setup), PackageContents.xml (the Autodesk bundle template)
build/                   # publish.ps1: tests, self-contained app, bundle, setup → artifacts/ (never committed or zipped)
ai/                      # per-round handoffs and build notes
```

## How it works

Each entry names where to look; the round's build notes in `ai/` have the full detail and the reasoning.

### Revit side and sessions

- **Extraction** (Revit thread, `SceneExtractor` + partials). Ticked categories (or the active view) are tessellated, coloured from materials and converted to metres around a scene origin. Elements retain review identities and metadata (ElementId, UniqueId, IFC GUID, host, phase, parameters and link). Extraction also captures levels, rooms, grids, lighting, materials, provenance and site coordinates/sun state. A progress window supports cancellation; extraction does not change the model.
- **Linked models.** Ticked loaded instances are extracted with the host's categories through their total transform, in the link phase named like the host's; their elements come after the host's (`link` = n), are read-only, and their rooms feed the readout where the host has none.
- **Sources and live sessions.** One `GameSession` uses an `IModelSource`. `FileModelSource` is read-only and has no per-frame work. `LiveSessionSource` pumps session messages and heartbeat checks on the game thread; its folder channel owns the watcher. Go extracts a snapshot and starts `BimGo.exe --session <id>`. Revit's heartbeat updates session status; external model changes are reported to the viewer, which can request a fresh extraction. Closing the document ends the live source.
- **Live review requests.** The viewer can ask Revit to refresh the snapshot, select/show elements (including clash pairs), create/update a view from the camera, and sync comment markers. `LiveDispatcher` handles requests on Revit's API thread. There is no model-edit journal or push path.
- **Revit views from BimGo's camera** (`GameSession.RevitViews`, Core `Live/RevitViews.cs`, `view.make` / `view.request`). NEW makes a perspective 3D view "BimGo NN"; UPDATE sets the active perspective view's camera and crop; the ribbon can ask the app for its camera. One transaction each.
- **Comment markers in Revit** (Core `Live/CommentMarkers.cs`, Revit `Bridge/MarkerSync.cs`, `Cmd_Markers`, app `GameSession.Markers`). One instance of the **BimGo Comment Marker** family (adaptive, one point, three status spheres, type "Default"; embedded in the add-in under `Resources/Families` and written to `%LocalAppData%\BimGo\Families`, compared byte for byte) per comment, its 18 shared parameters set by GUID (`tools/revit/BimGo_SharedParameters.txt`, all user-modifiable; a test checks the GUIDs). Markers are matched by a tag in extensible storage on each instance (schema `BimGoCommentMarker`, field CommentId), BimGo_Id second; the ids BimGo placed live in a DataStorage (schema `BimGoCommentMarkers`), so a marker deleted in Revit stays gone until "put back". `CommentMarkers.Plan` updates differing values, moves points over 1 mm, removes markers of deleted comments (full syncs) and places new ones; values are read back after a `Regenerate()`. One "BimGo: comment markers" transaction only when something differs. Live: `markers.sync` 1.5 s after the last comment change and once at the start. Ribbon → Comment markers: from the model folder's comments (full) or a .bimgo file's (add / update only). Options → Player: live on / off, remove closed, family path.
- **Model folders** (Core `Format/ModelFolders.cs`, Revit `ModelFolderResolver`). `Prepare` creates the folder and writes `model.json`; with sharing on, supported review sidecars and comment pictures are mirrored beside the model. If the folder can't be created, comments fall back to `%LocalAppData%\BimGo\Comments\<title>.bimgo-comments.json`.

### Engine

- **Drawing.** Batched, frustum-culled `glMultiDrawElements` per category × model; off-screen MSAA; fixed 120 Hz physics; one static BVH for picking and collision; hidden elements by degenerate indices.
- **Performance** (`SceneRenderer.Occlusion`, Core `OcclusionState`, `SceneRenderer.Prepass`, `GpuTimers`). Occlusion culling of the main view: chunk boxes queried with `ANY_SAMPLES_PASSED` after the opaque scene, answers read the next frame without waiting (Off / Auto / On; Auto culls from 250 k triangles in view); a cut or visibility change shows every chunk again until the next answers (`ResetOcclusion`). A depth pre-pass (invariant `SCENE_VS`, then `EQUAL`) lights each pixel once. Light quality (Low / Medium / High: 8 / 16 / 32 shadowed lights) limits the live view. Performance details show GPU ms per stage. A per-machine frame-rate limit is handled by `GameSession.FrameCap`.
- **Shadows.** Cascaded shadow maps with glass transmittance (one glass layer); cascades re-render only when they change. **Ambient occlusion:** half-resolution geometry pre-pass, 12-tap SSAO + depth-aware blur, ambient term only.
- **Artificial lights** (`ArtificialLighting`, `LightShadows`). Glow from Revit self-illumination anywhere, plus lamp / LED / lens / diffuser keyword materials (or a guessed lens) inside Lighting Fixtures; bloom. One light per fixture (lumens / kelvin from its parameters when readable, else 1000 lm / 3500 K). The live view takes the 32 lights that add most (output ÷ distance², at least 1 m; last frame's count 1.5 × so the choice is steady; reach 0.22 × √lm, 3–12 m), each with a cached omnidirectional 6 × 256 px shadow map. Hidden fixtures go dark.
- **Light profiles** (Core `LightProfiles.cs`, `LightProfileModels.cs`, `LightProfilePolar.cs`; `GameSession.LightProfiles`). Extraction finds each fixture type's photometric web file, checks it parses and carries it by content (`ies/<hash>.ies`), with each light's orientation (gamma 0 along the family's −Z, C 0° along its X; the web's tilt turns the aim). Revit spot / hemispherical distributions become generated profiles (`gen:spot:<beam>:<field>`, `gen:hemi`); spherical lights keep BimGo's lobe. `IesData` reads LM-63 type C (TILT factors applied by the aim's angle from straight down); `LightProfile` resamples to 32 gamma × 16 C bytes plus a scale so a profile moves light, never adds it. Five built-ins are generated in code. The renderer supports up to 24 profiles in the `LightProfiles` std140 block.
- **Materials, Realistic mode** (`SceneExtractor.Materials`, `TextureLocator`, `MaterialTextures`). Per material: render colour and colour texture by appearance schema, placement and per-vertex surface coordinates. Missing images fall back to the shading colour or a CC0 keyword proxy. Material and proxy data are retained in the snapshot and renderer.
- **Reflections** (`ReflectivityReader`, `ReflectionProbes`). Material reflectivity and roughness drive probe-based reflections in the Realistic renderer; probes are captured progressively and refreshed after scene or lighting changes.
- **Sky, water and grass.** Procedural clouds, sun and glare are reflected by glass and probes. Water rendering supports material overrides; **grass blades** in Realistic mode use a top-down `GrassField` to drive instanced clumps around the eye.
- **Night sky** (Core `LunarPosition`, `SunLighting`, `SkyLook`, `SKY_FS`). The moon's place (low-precision elements + main perturbations + parallax, ≈ ¼°) and phase; below −1° sun altitude the moon is the light (0.10 × the sun at full × phase × the slider). Stars: hashed cells on the celestial sphere turned by sidereal time, latitude and true north; a Milky Way band. Probes draw no stars.

### Walkthrough and review tools

- **Navigation and physics.** `CharacterController` handles walking collision and step-up against the static scene geometry.
- **Measure** (`MeasureGun`, Core `MeasureMath`). Distance (N: normal projection), area (corners on the first point's plane, ear-clipped fill), angle, clearance (vertical from the aimed point, or level across from a wall). Saved in `measurements.json` (model folder or the .bimgo); I shows / hides, E exports CSV.
- **Display units** (Core `Units`, App `UnitFormat`): metric, or imperial feet-inches to 1/8" (or decimal feet). CSV exports stay in Revit internal metres; snaps stay metric.
- **Comments as issues** (`CommentStore`, `GameSession.Comments`). Text, author, marker, level, element (id, UniqueId), status, priority, assignee, replies, the viewpoint (feet, yaw, pitch, fly, eye height, cut) and pictures: a 192 × 108 thumbnail plus a larger picture (≤ 1280 px) for BCF snapshots (`comments/<id>.jpg`). **Markup** (`GameSession.Markup`) burns arrows, boxes, ellipses, pen and text into the picture and thumbnail, keeping the unmarked original (`<id>_original.jpg`) so MARKUP… always starts clean.
- **BCF** (`GameSession.Bcf`, Core `BcfFile`, `BcfMapping`, `IfcGuid`). Export: plain BCF 2.1 `.bcf` (the comments the panel shows; one topic per comment, GUID = comment id; a perspective viewpoint from the saved view in shared (default), project or internal coordinates; the element as IFC GUID + ElementId; the picture as snapshot; the cut as clipping planes). Import 2.0 / 2.1 / 3.0: a topic with a known GUID is merged (status, priority, assignee, new replies); others become comments (marker where the view's centre ray meets the model).
- **Section box and plane** (`GameSession.Section`, `SceneRenderer.Section`, Core `SectionCut`). An axis-aligned box and / or one free plane (internal metres). The scene and AO pre-pass discard what the planes remove (`CLIP_GLSL`, ≤ 7 planes); caps by stencil per plane whose cut-away side holds the eye, in one flat colour. Shadows, probes, the minimap and the ground ignore the cut; picking skips cut geometry, collision doesn't. Saved with the model, in bookmarks and comment views, and as BCF clipping planes.
- **Colour profiles** (Core `AppearanceProfiles`; App `GameSession.ColourProfiles`, `.ColourProfilesPanel`, `SceneRenderer.Profile`). Named profiles per model (`visibility.json` → `appearance`). By value (a field or an extracted parameter: one row per value; or number ranges by equal width, equal count or custom breaks) or by search set (first match wins); rows can be see-through or hidden; the others ghosted, normal or flat. Each vertex carries its element index; one RGBA8 texel per element holds the colour and mode, so a new profile rewrites that texture only; ghosts draw in their own pass. EXPORT / IMPORT profile files.
- **Grids and levels** (`SceneExtractor.Grids`, Core `GridData` (`GridLayout`, `GridNodes`, `GridLocator`), `GridOverlay`, `GameSession.Grids`, `.GridNodes`). Host and link grids (multi-segment grids chained) drawn at a constant pixel width on the levels `GridLayout.ShownLevels` picks, with bubbles and level tags; intersections as dots (hover labels, go there, Measure snaps); `GridLocator` gives a clash its nearest intersection and storey. Saved in `visibility.json`.
- **Rooms** (`GameSession.Rooms`, `.RoomOverlay`, Core `RoomData`, `Format/RoomDataFiles.cs`). Find room (Ctrl+F): search by number, name, level or area; GO stands the player on a clear floor spot nearest the room's middle. **Room data overlay** (Shift+N): floating tags at the room's most open point (`RoomTagPlacement`), up to four picked parameters, fading behind walls; a **target check** (a value parameter against a target parameter, ± / at least / at most, tolerance %) colours tags, a floor tint and the FIND list. Set up on FIND ROOM → ROOM DATA; saved in `visibility.json` (`rooms`).
- **Visibility.** Walkthrough-only hiding (Scan: I hides, Shift+I isolates a category), category and link toggles (CATEGORIES & LINKS), saved per model; bookmarks keep them.

### Clash detection

Core `Clashes/`, App `Game/Clashes/`. **Dormant** until Y or CLASHES (a file's `clashes.json` is carried through saves untouched); then it loads `clashes.json` or seeds two starter tests. **Search sets:** rules on category, family, type, level, phase, model and extracted parameters with operators (is, is one of, contains, number ranges; "not" operators take elements out), in rule groups nested to any depth. **Tests:** A × B or A × itself, hard (deeper than the tolerance) or clearance, on the geometry as walked; sweep and prune over boxes, then triangles in parallel (Möller tri–tri), ≤ 10,000 clashes per test. **Across runs** a clash keeps its id by test + element pair (found again → active, missing → resolved; review fields stay). **Clash mode** (Y): a docked list, flying, a section box round the current clash, ghost / wireframe / real / hidden, statuses, R shows the pair in Revit. **Groups** (`ClashGroup.ClashIds` is the truth; auto by element / level / category / grid; by box, pick points, cluster). Clashes and groups become comments (and so BCF). **Reports:** self-contained HTML and Navisworks-style XML; BimGo report JSON merges another copy's statuses. Tests and sets export / import with link / level reconciliation by name.

### Input, UI and the app shell

- **Input** (Core `InputCatalog`, `KeyChord`, `KeyMap`; App `Platform/Hotkeys`, `InputState`, `GameSession.Controls`, `GameSession.Input`). Actions define keyboard bindings and context-specific situations; `CurrentSituation` follows `UpdateFrame` priority for F1 help. `KeyMap` answers `Pressed` / `PressedOrRepeated` / `Down` / `Axis` without allocating. Settings store only changed key bindings.
- **UI.** One `UiBatch` per frame (font atlas, clipped scroll regions), the panel shell for big panels and docks for the cursor modes (see the conventions above); the HUD's left column (status, coordinates, legends, F1) and right column (minimap and review panels).
- **App shell** (`Program`, `Shell/`). One window alternates between the home screen (live sessions, Open, recent files with thumbnails saved in each `.bimgo`, drag-and-drop) and walkthroughs. Single instance: a second launch drops a request in `%LocalAppData%\BimGo\App\inbox\` (only existing `.bimgo` paths and valid session ids are accepted) and brings the window forward. The installed copy keeps `.bimgo` registered to itself.
- **Install and first run** (`installer/`, `build/publish.ps1`, `GameSession.Welcome`, `LaunchSettings.SafeStart`, Core `Live/VersionCheck`). The setup installs the self-contained app and the bundle (Revit 2025 / 2026 / 2027 components in `PackageContents.xml`, each year loading only its own), removes developer copies under `Revit\Addins\<year>\`, refuses to run while Revit or BimGo is open, runs `--register` / `--unregister`, and on uninstall asks whether to remove settings and logs (per-model data always stays). The first walkthrough on a PC shows a welcome card (keys, START WALKING, ONLINE GUIDE → `docs/`; settings `WelcomeShown`). Holding Shift at start (or `--safe`) is a **safe start**: `LaunchSettings.LoadOrDefault` gives defaults with the Basic profile and `Save` does nothing for that process. **Version check:** Go compares the add-in's version with BimGo.exe's file version and asks before going on; the app compares the session's `AddinVersion` with its own and shows an important toast (`VersionCheck.SameRelease` compares major.minor.patch).
## The `.bimgo` format (version 1)

A ZIP (extension masked); JSON camelCase; writes are atomic (`.tmp` then replace); readers refuse newer versions, read missing optional fields as their defaults and drop damaged optional parts without failing the load. The same JSON shapes are used in the live model folder.

| Entry | Content |
|---|---|
| `manifest.json` | `format`, `formatVersion`, generator, `kind` (`revit-export` / `save` / `live-snapshot`), title, created / saved, provenance, extraction options (incl. `activeView`), counts |
| `model.json` | origin offset, bounds, site (incl. shared transform, latitude / longitude / time zone, `sunStart`), phases (`phaseId/Name`, `existingPhaseId/Name`, `phaseNote`), spawn, levels (`storey: false` when not a building storey), rooms (`link`), categories (catalog keys), `links[]` |
| `elements.json` | per-element review identity and metadata, category, family/type, level, host, phase, link, bounds and opaque / transparent index ranges |
| `geometry.bin` | `BGEO` header (version, vertex size 28, counts), `SceneVertex[]`, `uint[]` indices |
| `parameters.json` | optional extra parameters: pooled names / values, per-element rows |
| `rooms.json` | optional: every room's parameters: pooled `names` / `values`, `numbers` (aligned with `values`: the value in display units, null when not numeric), `rows` aligned with `model.json`'s rooms; `model.json` rooms gain `uniqueId`, `id`, `level`, `area` (m²); `visibility.json` gains `rooms` (the overlay: `tags`, `height`, `distance`, `throughWalls`, `linkRooms`, `shown`, `checks`, `value`, `target`, `tolerance`, `rule` within / atleast / atmost, `floorTint`) |
| `comments.json` | comments/issues (marker, text, author; optional `status`, `priority`, `assignedTo`, `updated` / `updatedBy`, `replies[]`, `view`, `thumbnail`, `elementUniqueId`, `snapshot`, `clashId`) |
| `comments/*.jpg` | optional: comment pictures for BCF snapshots, named in `comments.json` (`snapshot`); a marked-up picture's unmarked original (`snapshotOriginal`, `comments/<id>_original.jpg`) |
| `thumbnail.jpg` | optional: the view at the last save, 384 × 216 JPEG, for the start screen |
| `bookmarks.json` · `sun.json` · `visibility.json` | optional saved viewpoints and home; sun / sky state and location; hidden categories, links and elements, section box / plane, grids, room overlay and colour profiles |
| `lighting.json` · `ies/*.ies` | optional: glowing vertex runs and fixture lights; per light `ies` (a file hash), `aim` / `across` (gamma 0 and C 0° axes; left out at straight down / X for lights without a file), and `ies` (`hash`, `name`) listing the photometric files carried as `ies/<hash>.ies` (text) |
| `light-profiles.json` | optional: `version` 1, `types` (`familyType` "Family : Type", `profile` = `revit` / `lobe` / `builtin:downlight-narrow` · `downlight-medium` · `flood` · `wall-washer` · `pendant` / `ies:<hash>`), `instances` (per-fixture choices by UniqueId), `imports` (`hash`, `name`, `text`: .ies files imported in the app); also in the live model folder, and a Revit Export embeds it |
| `measurements.json` | optional: the Measure gun's measurements (`version` 1, `model`, `hidden`, `measurements`: `type` distance / area / angle / clearance, `points` flat x, y, z Revit internal metres (distance 2, angle 3: arm, vertex, arm; clearance 3: far, point, near; area 3–64), `normalX/Y/Z` (area plane; clearance axis, zero = vertical), `value` / `value2`, `above` / `below`, `createdUtc`); also in the live model folder, and a Revit Export embeds it |
| `materials.json` · `material.bin` · `textures/*` | optional (Realistic): material table (colour, texture, placement, tint, invert, reflection fields…, `seeThrough` when see-through at extraction), per-vertex material index + surface coordinate, embedded images |
| `clashes.json` | optional clash-review data: tests, sets, results, groups, statuses, comments and report metadata |
| `grids.json` | optional: `version` 1, `grids` (name, `link` (absent = host), `points` flat x, y scene metres, `bottom` / `top` 3D extent (absent = unknown: every level), `curved`); written when the model has grids |

Sun settings (`sun.json`) include sun time/location, shadow and sky intensities, cloud cover/speed, sun size/glare, and night-sky state.

Clash setup files (EXPORT TESTS… / SETS…): readable JSON, `format` `bimgo-clash-tests` or `bimgo-clash-sets`, `version` 1, `modelTitle`, `generator`, `exportedUtc`, `sets` and `tests` (as in `clashes.json`, no run state), `links` (`uniqueId`, `name` of each link the rules name). Never clashes or history.

Settings (`settings.json`) carry extraction and in-app display choices; notable areas include categories and phases, linked models, texture extraction/proxies/search folders, lighting and reflections, quality profile, sidecar sharing, display units, clash review, key bindings, water/glass/grass appearance, frame rate, light quality and occlusion.

Model folders (`%LocalAppData%\BimGo\Models\<title>_<hash>\`) hold live review sidecars such as comments, bookmarks, sun/visibility state, measurements, clashes and comment pictures. When sharing is enabled, supported sidecars and comment pictures are mirrored beside the model. The app also keeps `%LocalAppData%\BimGo\LastLive.json` for the start screen.

## The live session protocol (version 1)

| Direction | Type | Payload |
|---|---|---|
| app → Revit | `hello` / `detach` | pid, version / none |
| Revit → app | `hello.ack` | title, Revit version, new and existing phase |
| app → Revit | `extract.request` | reason |
| Revit → app | `extract.ready` / `extract.failed` | snapshot path, number, counts, seconds / message |
| app → Revit | `select.elements` | ElementIds; optional `linked[]` (link instance + element); optional `hosts[]` (host elements joining a linked selection) and `clashView` (SHOW IN REVIT: `name`, `sectionBox`, min / max, eye, direction; Revit internal metres) |
| Revit → app | `select.result` · `model.changed` · `session.closing` | success / counts / reason |
| app → Revit | `view.make` | `action` (`create` / `update`), `askedInRevit`, eye, forward, up (Revit internal metres), horizontal FOV (degrees), aspect |
| Revit → app | `view.result` · `view.request` | success + message (shown as a toast) · the ribbon asks for the camera (`action`); the app answers with `view.make`. `hello.ack` gains `revitViews: true` |
| app → Revit | `markers.sync` | `markers[]` (id, x / y / z Revit internal metres, title, comment, status, priority, author, assignedTo, created, updated, level, element, replies, picture, isOpen / isInProgress / isClosed / isHighPriority), `full`, `replaceAll` |
| Revit → app | `markers.result` | success, message, placed / updated / moved / removed / deletedInRevit / skipped; `hello.ack` gains `commentMarkers: true` |

Envelope: `protocol`, `id`, `seq`, `sessionId`, `type`, `replyTo`, `sentUtc`, `payload`; files `<utc>-<seq>-<type>.json` (`.tmp` then rename), read by a watcher + 1 s poll, validated (session, protocol, 4 MB cap), de-duplicated and deleted. The protocol carries session attachment, refresh, selection/show-in-Revit, camera-view requests and comment-marker sync; capability flags in `hello.ack` gate view and marker requests.

## Open build

Every build up to Z-P (pre-installer cleanup) is built and confirmed by Gavin; their notes stay in `ai/`.

**Open: Z-E, installer and first run** (`ai/261023a_Installer_ZE`; not compiled here, the scripts not run). To verify: the solution builds with the version from `src/Directory.Build.props`; a Debug R2x build deploys into the bundle and removes `Revit\Addins\<year>\BimGo*`, and Revit loads BimGo once from the bundle (per-user `ApplicationPlugins`); `build\publish.ps1` runs end to end and the setup installs, upgrades over itself, registers `.bimgo`, refuses while Revit / BimGo run, and uninstalls (with and without removing settings); the welcome card shows once; Shift at start gives a safe start; a version mismatch is reported at Go and in the app; `docs/controls.md` is found by the controls test; the docs render on GitHub with the placeholder images.

## Known limitations
- File snapshots are read-only. Live refresh is a full re-extract; Show in Revit needs the session's model to be Revit's active document. One window walks one model.
- Linked models: top-level instances only; read-only. Project coordinates ignore the base point's own angle to true north.
- Active view only: plans / sections follow their view range; temporary hide / isolate may not be honoured.
- Rendering: one glass layer for shadows; no cascade blending; light shadows 256 px per face, glass doesn't cast them; AO is screen-space; Realistic has no bump maps or cutouts and world-anchored texture origins. Probes are static captures (box-projected; a room without reflective surfaces reflects the sky). Clouds don't light or shade.
- Light quality: Medium by default in the live view (16 shadowed lights, 8 soft); lights crossing the 8 / 16 line switch shadows.
- Occlusion culling (Auto by default: culls while ≥ 250 k triangles are in view): the main view only; a chunk coming into sight from behind a wall shows a frame late.
- Light profiles: spherical Revit lights keep BimGo's lobe; a spot's tilt is read like a web's (90° = down); IES tilt factors use the aim's angle from straight down for every lamp geometry; type A / B photometry is refused; 16 C × 32 gamma steps (very narrow beams soften); the live view ranks lights by output ÷ distance², not by what's on screen.
- Grass: not in AO or the minimap; no steep banks (> ~70°); under a roof garden over a lawn the top one wins.
- Section: one free plane (BCF keeps the first of several); caps need closed solids; transparent geometry isn't capped; the minimap shows the uncut plan. Profile-coloured caps colour the surface seen through the cut (a solid inside another takes the nearest one's colour).
- BCF: plain 2.1 out (no markup, coloured / hidden components or extensions); first viewpoint only on import; FOV clamped to 45–60°. Shared comment pictures (sharing on) are copied, never deleted, beside the model (`<model>.bimgo-comment-pictures`).
- Review tools: areas are planar; clearance is vertical (floors / ceilings) or level across (walls), not along a sloped normal. Markup is burned in. Units: snaps and eye-height steps stay metric; CSV in metres.
- Clash detection: hard depth is an estimate; an element wholly inside another isn't reported; closed solids assumed; no MEP connectivity; a test keeps its first 10,000 clashes; the wireframe view shows triangle edges; clash pictures have no AO or glow; row pictures live for the session; clash comments' text is set when made; SHOW IN REVIT adds one view ("BimGo clash").
- Colour profiles: by-set profiles follow clash detection's sets; quantile ranges merge repeated edges (fewer ranges than asked); a value on a break goes in the lower range.
- Key bindings: actions can have up to three keyboard chords; text boxes keep their own keys. See `docs/controls.md` for the generated defaults.
- Silk.NET may bring a newer `System.Text.Json.dll` beside `BimGo.exe` (behaviour identical).
- Install: not code-signed for 1.0 (SmartScreen warns on the download; Revit asks once whether to load an add-in from an unverified publisher). Per user only (no machine-wide install). A Debug build writes a `PackageContents.xml` listing all three Revit years, so a year never built on that PC may report a missing add-in; build it once or delete its entry. The welcome card and docs links point at GitHub (`main`), so offline PCs get no guide.

## Roadmap

- **Done:** v1–v7 and 1.0 (live sessions, files, sun, links), rendering (SSAO, lights, materials, reflections, probes, IES profiles), review tools (screenshots, comments/issues, BCF, section box, measure, markup, rooms, colour profiles, grids, clash detection), night sky, keyboard input, performance (occlusion culling, depth pre-pass, light quality), Revit review integration (room data overlay, comment markers) and installer cleanup.
- **Next:** Z-E installer and first run (open); then a **beta** on a few other PCs (integrated graphics, older drivers, high-DPI laptops, colleagues' Revit), real screenshots and GIFs in `docs/images/`, and the **1.0 release** (`docs/releasing.md`).
- **Later:** live sharp mirrors ("mirror" materials only, one plane, off by default; the full live retry was judged not worth it before v1: see the X-C1 notes); OpenXR VR; review tools (find element search, accessibility checks, travel-distance tape, profile schedule CSV); IFC import; scale part 3 (small-detail culling, simplified meshes) if big models need it.
- **After v1:** async sharing through cloud folders (each person writes only their own small files, merged on read; a poll with "Sam added 2 comments" toasts; care for cloud-only placeholders). Shelved until after v1 because it changes the single-player feel.
- **Parked:** real-time multiplayer (it would make BimGo a hosted service; lighter steps first if wanted: one BimGo hosting on the office network, a spectator mode).

## Dependencies

BimGo itself is MIT-0 (`LICENSE`); the packages below are MIT, whose notices must still ship with the app. BimGo.Revit ships no packages. Licence texts: `THIRD-PARTY-NOTICES.txt` (copied beside `BimGo.exe` with `LICENSE.txt`).

| Package | Version | Licence | Used in | Why |
|---|---|---|---|---|
| Silk.NET.OpenGL | 2.23.0 (pinned) | MIT | BimGo.App (`Native/Gl.cs` only) | OpenGL function bindings |
| Silk.NET.Core, Silk.NET.Maths | 2.23.0 (transitive) | MIT | BimGo.App | Required by Silk.NET.OpenGL |
| Microsoft.DotNet.PlatformAbstractions, Microsoft.Extensions.DependencyModel (+ small System.* packages) | transitive | MIT | BimGo.App | Required by Silk.NET.Core |
| MSTest.Sdk | 4.4.1 (pinned in the Sdk attribute) | MIT | `tests/BimGo.Core.Tests` (dev-only) | Test framework and runner |
