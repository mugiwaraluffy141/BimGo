# Remove legacy presentation and editing features

Status: scope and execution approved by Minh on 2026-11-26. Implementation and automated verification complete 2026-11-29; manual/live acceptance pending. Nothing committed, pushed or deployed.

## Objective and approved scope

Remove the disabled legacy features completely, including their runtime/UI, input actions, feature-only data models/readers/writers, compatibility hooks, resources and tests/documentation that only support removed functionality:

- Tours, camera paths, video/media recording and sun time-lapse.
- Sun-hours, daylight-factor and lux studies.
- Entourage placement/replacement, family library, move/clone/delete editing, edit journal and corresponding Revit write-back.
- Gamepad/controller handling/settings and kiosk mode.

Do not preserve removed feature data when opening and subsequently saving older `.bimgo` files. Do not delete or rewrite any existing user file, sidecar, setting or installed application as part of implementation. Unsupported old payloads may be ignored; retaining a dedicated legacy preservation layer is out of scope.

## Preserve

Clash tests/sets/review/exchange/reports, issues/comments/replies/markup/BCF/markers, live extraction/refresh/selection, model open/save, static bookmarks, ordinary screenshots, current mouse/keyboard navigation, Scan/Measure, local-only hide/isolate/visibility, section box, rooms/grids/coordinates/colour profiles and their shared rendering/math. Do not remove lighting, materials, ordinary sun/sky or shared geometry simply because legacy features referenced them; remove feature-specific dependents rather than breaking active review.

## Execution order and gates

1. Inventory dependency boundaries and identify small implementation slices.
2. Remove presentation/study features and their persistence in buildable increments.
3. Remove placement/library/editing and write-back in buildable increments.
4. Remove controller/kiosk configuration and hooks.
5. Remove stale resources/docs/tests, add regressions for retained workflows and discarded old payloads.
6. Sol reviews Luna changes and independently verifies relevant checks; send actionable findings back to Luna until resolved.

Keep each slice focused and aim for at most five files; if a coupled compile boundary requires more, explain it rather than leaving a broken intermediate state. No commits/deployments during this work.

## Verification

```powershell
dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release
dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release
dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false
git diff --check
```

Check available Revit build configurations/API paths before selecting the relevant build command. Do not claim live Revit/Excel/desktop acceptance from unit tests; record unavailable manual checks explicitly.

## Acceptance

- [x] Removed features have no executable feature path, dedicated persistence/compatibility model, selectable control or feature-only resources left in product code.
- [x] Removed actions are actually removed, not only hidden or replaced with no-op stubs.
- [x] Older optional payloads for removed features are not re-emitted on save; retained geometry and review data have regressions.
- [x] Retained workflows build and pass applicable tests; removed feature-only tests are removed with their implementation, not to conceal a failure.
- [x] Documentation describes the current app rather than inaccessible features.
- [x] Opus review has no outstanding actionable findings; exact automated results and manual acceptance gaps recorded.

### Manual acceptance (pending - Minh)

- [ ] Open a model; navigate; Scan, Measure, hide/isolate, section box, static bookmarks, F12 screenshot.
- [ ] Open and re-save a file containing legacy payloads.
- [ ] Run and re-run clashes; group, status, notes, assignee; HTML/XML/XLSX/JSON export.
- [ ] Issues, replies, markup, BCF import/export, markers.
- [ ] Live Revit: Go, heartbeat, refresh, select/show clash, review data kept after refresh.
- [ ] Renderer check after removing dynamic elements/billboards.

Revit 2026/2027 API is not installed, so those configurations were not built.

## Execution log

- Dependency inventory completed by Luna. Shared boundaries include static bookmarks, sun/sky/lighting, local visibility, character-controller physics, review source heartbeat/extraction/selection and file geometry. These must survive legacy removal.
- Presentation/studies, editing/entourage/library/write-back, gamepad/kiosk/legacy controls, and docs/resources removal were implemented by Luna and reviewed by Sol in earlier rounds. Fixes made after Sol's review: legacy template sanitization (including vertex/index remap), empty clash identity guard, vertex map produced only when sanitizing, JSON comments/trailing commas accepted, and disabled control stubs removed.
- User-facing documentation cleanup implemented by Luna and reviewed by Sol. Removed dedicated media/kiosk guides, study-only instructions and feature-only screenshot assets. Retained ordinary lighting/rendering documentation without advertising disabled shortcuts. No runtime-completion claim is made by documentation cleanup.
- Later editing removal must replace the edit-oriented `IModelSource` / file source contract with only retained source functionality; remove `EditRequest`/`EditResult`, journal push and corresponding Revit message branches rather than keeping reject-only handlers. `LiveSessionSource` must retain heartbeat, refresh, selection, notices and marker/view support.
- Revit API DLLs were found at default install paths for 2023/2024/2025, not 2026/2027. Relevant non-deploying build configurations: `Release R23`, `Release R24`, `Release R25`; runtime host acceptance remains separate.
- Independent Revit slice completed by Luna while presentation/study work continues: removed edit/journal message rejection handlers, entourage sidecar export and slot extraction, movability/demolition helpers and collapsed gizmo snap settings. Sol reviewed and requested removal of remaining dead edit helpers and inaccurate shortcut labels; Luna corrected them. Ordinary category geometry, phase filtering, live review and marker/view operations are retained.
- 2026-11-29: Minh changed the workflow to Opus 5.5 review / Sonnet 5.5 implementation. Opus ran the integrated sequential builds before fixes (App Release, Core net48, Revit R23/R24/R25: all 0 errors; `git diff --check` only line-ending notices), then audited product source and found leftovers: stale Revit tooltips/Options text describing Demolish/Gizmo/Clone/journal/write-back; a user-facing reflections help string and lighting help/toast text mentioning videos/batch stills/photo mode; orphan hooks (tour sun-blend field, `ApplyVisibility` record flag, screenshot suffix, photo legend parameters, grid `widthScale`); stale comments; and a missing vertex-index bounds check in legacy-template sanitization (now `InvalidDataException`). Sonnet fixed these across three rounds; Opus reviewed each round.
- Final automated results (2026-11-29): App Release build 0 errors / 125 warnings; Revit R23, R24, R25 each 0 errors / 39 warnings; Core tests 430 passed, 0 failed; App tests 88 passed, 0 failed; `git diff --check` clean apart from LF to CRLF notices. Known remaining noise: CS1573/CS0419 XML-doc warnings (pre-existing kind) and Git LF to CRLF notices.

## Boundaries

- Always preserve unrelated user work and inspect shared callers before deleting.
- Ask before extending removal to active rendering/settings or changing mandatory file/protocol versions.
- Never run broad filesystem deletion, discard unrelated changes, alter Office settings, deploy, commit or push without a separate request.
