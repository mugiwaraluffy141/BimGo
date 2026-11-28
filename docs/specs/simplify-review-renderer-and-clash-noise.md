# Simplify the renderer/navigation for clash review and filter insulation clash noise

Status: scope approved by Minh on 2026-11-29. Not started. Workflow: Sonnet 5.5 implements, Opus 5.5 reviews.

Goal: BimGo is an internal clash-review tool. Remove presentation rendering and first-person walking that do not
help clash review, and stop reporting insulation/lining clashing with the pipe or duct it wraps. Keep everything
simple; no new features.

## Approved decisions (Minh, 2026-11-29)

| Topic | Decision |
|---|---|
| Lighting | One fixed directional light + ambient, no shadows, plain-colour background. |
| Camera | Free fly + orbit everywhere: WASD flies through geometry (no gravity, collision, step-up or eye height), right-drag orbits, middle-drag pans, wheel zooms (as clash mode does today). |
| Rooms | Remove the 3D room overlay/labels; keep room data so the clash card still names the room at the clash point. |
| Clash noise | Skip insulation/lining against the element it wraps. Nothing else (no system/link/nested-family rules). |
| Improvements/additions | None beyond the above (no dashboard, priority, Navisworks import, Excel changes). |

## Remove

Code, UI/shortcuts, settings, sidecars/persistence, resources, tests and docs that serve only:

- **Sun, sky, location and time:** solar/lunar position, night sky, weather, lightning, places index (`places.tsv`),
  sun panel and its play-through-day animation, location picking, sun sidecar/settings.
- **Shadows:** shadow maps and light shadows.
- **Artificial lighting:** fixtures, IES/light profiles, fixture profiles, emissive lighting payload use.
- **Reflections:** reflection probes, planar and screen-space reflections, reflective planes.
- **Grass and water.**
- **First-person walking:** gravity, `CharacterController` collision/step-up, eye-height presets and their settings.
  Bookmarks and room/grid "go to" keep working by placing the camera directly.
- **Room overlay:** 3D labels/readouts and their settings (not room data — see Keep).
- Revit extraction that only feeds the removed features (e.g. lighting/fixture/IES extraction, reflectivity,
  location/sun export) and the matching Options window controls.

Do not preserve removed payloads when re-saving older `.bimgo` files; ignore them on read. Do not delete or rewrite
user files, sidecars, settings or installed apps during implementation.

## Keep

Clash sets/tests/run/review/groups/status/notes/assignee/reports (HTML/XML/XLSX/JSON), comments/BCF/markup/markers,
live Revit session (Go, heartbeat, refresh, select/show, views), model open/save, static bookmarks, F12 screenshots,
thumbnails and clash pictures, Scan/Measure/Comment, hide/isolate, section box, grids and coordinates, colour
profiles (incl. legend in screenshots), materials and textures, proxy materials, room data used by the clash card and
room grouping/lookup.

Removing a shared renderer piece must not break the retained views: geometry must stay readable (materials, depth,
transparency, ghosting, section box, highlights).

## Clash noise: insulation/lining

`ClashEngine.Skipped` already skips a host with its inserts in the same model via `ElementRecord.HostId`. Reuse it:

1. `SceneExtractor.HostIdOf` (Revit): for `InsulationLiningBase` (pipe/duct insulation, duct lining) return
   `HostElementId`.
2. Also return host ids for elements inside linked models (the old "always 0 for links" rule existed for the removed
   edit cascade). The engine only compares ids when both elements are in the same link, so ids stay in one namespace.
3. Update the `ClashEngine`/`HostIdOf` doc comments and `docs/clash-detection.md` (one sentence: insulation/lining is
   not reported against what it wraps; older `.bimgo` files need re-extraction to benefit).
4. Tests: Core test that an insulation-like element with `HostId` = pipe is skipped in a hard test and a clearance
   test, still clashes with other elements, and that the same pair in different links is not skipped.

Clash identity (test + element pair) is unchanged; existing clashes for skipped pairs become resolved on the next
complete run, as the merge rules already do.

## Execution order

1. Inventory dependencies (Sonnet), Opus reviews the inventory before deletion starts.
2. Clash noise (small, independent) — implement, test, review.
3. Lighting/sky/shadows/reflections/grass/water/artificial lights — replace with the fixed light; buildable steps.
4. Walking → free fly; eye height and collision removed.
5. Room overlay removal (keep room data).
6. Revit extraction/Options cleanup, docs, controls regeneration, tests.
7. Opus final review of the whole diff; fixes go back to Sonnet.

Run builds/tests sequentially (shared obj/assets). No commits, pushes or deployments without Minh's request.

## Verification

```powershell
dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release
dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release
dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false
dotnet build src/BimGo.Core/BimGo.Core.csproj -c Release -f net48
dotnet build src/BimGo.Revit/BimGo.Revit.csproj -c "Release R23" -p:DeployBimGoLocally=false
dotnet build src/BimGo.Revit/BimGo.Revit.csproj -c "Release R24" -p:DeployBimGoLocally=false
dotnet build src/BimGo.Revit/BimGo.Revit.csproj -c "Release R25" -p:DeployBimGoLocally=false
git diff --check
```

Manual (Minh): open a model and check geometry readability; fly/orbit/pan/zoom; bookmarks; clash run and review;
an insulated pipe through a wall reports the pipe–wall clash but not pipe–insulation; live Revit refresh.

## Acceptance

- [ ] Removed features have no executable path, setting, control, persistence or feature-only resource left.
- [ ] Retained views render readable geometry with the fixed light; no shadows/reflections/sky code remains.
- [ ] Navigation is free fly + orbit; no gravity/collision/eye-height code or settings remain.
- [ ] Clash card still shows the room; the room overlay is gone.
- [ ] Insulation/lining vs. its host is skipped (host model and links) with tests; other clashes unchanged.
- [ ] Builds/tests pass; docs and `docs/controls.md` describe the current app.
- [ ] Opus review has no outstanding findings; manual gaps recorded.

## Execution log

- 2026-11-29: Scope and decisions approved by Minh. The previous legacy-removal cleanup is still uncommitted in the
  same working tree; this work builds on it.
