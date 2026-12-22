# Unity Fullscreen Play - Technical Documentation

## Table of Contents

1. [Problem Statement](#problem-statement)
2. [Research](#research)
   - [Why Unity Lacks Native Fullscreen Play](#why-unity-lacks-native-fullscreen-play)
   - [Existing Solutions](#existing-solutions)
   - [Technical Approaches Analyzed](#technical-approaches-analyzed)
3. [Architecture & Implementation](#architecture--implementation)
   - [Package Structure](#package-structure)
   - [Core Components](#core-components)
   - [Technical Deep Dive](#technical-deep-dive)
4. [Design Decisions](#design-decisions)
5. [Platform Support](#platform-support)
6. [Known Limitations & Edge Cases](#known-limitations--edge-cases)
7. [Release Infrastructure](#release-infrastructure)
8. [Summary](#summary)

---

## Problem Statement

Unity Editor provides three play modes for the Game view: **Play Focused**, **Play Maximized**, and **Play Unfocused**. Even "Play Maximized" only fills the Game tab within the editor layout - it does not provide a true fullscreen experience matching what the player sees in a built executable.

This is a fundamental workflow problem:

- **Building the project** to test fullscreen behavior is extremely time-consuming (minutes to hours depending on project size).
- **Visual differences** between the Game tab and true fullscreen include: visible editor chrome, incorrect aspect ratios, taskbar interference, and display scaling artifacts.
- **Input behavior** differs - fullscreen games handle cursor confinement, multi-monitor focus, and keyboard capture differently than a windowed Game tab.
- **Performance profiling** in fullscreen more accurately reflects production conditions since the GPU isn't also rendering the editor layout.

The goal: create a Unity package that adds a "Play Fullscreen" option, launching the Game view as a borderless window covering the entire screen - mimicking a built executable without the build step.

---

## Research

### Why Unity Lacks Native Fullscreen Play

Unity's editor architecture treats the Game view as just another dockable panel (`EditorWindow`). The editor's window management system is designed for a multi-panel layout, not for individual panels to break out into exclusive fullscreen. Key reasons Unity hasn't added this natively:

1. **Editor stability** - A fullscreen Game view that crashes or freezes would lock the user out of the editor entirely. Unity's conservative approach avoids this risk.
2. **Multi-window architecture** - Unity's `ContainerWindow` system (internal) manages all editor windows. Making one panel fullscreen requires bypassing this system.
3. **Cross-platform complexity** - True fullscreen behavior differs significantly across Windows, macOS, and Linux. Each platform has different APIs for taskbar hiding, window layering, and exclusive display access.
4. **Play Maximized is "good enough"** - For most workflows, Play Maximized approximates the experience. The gap only matters for resolution-sensitive UI work, performance profiling, and immersive testing.

### Existing Solutions

We analyzed several existing approaches:

#### 1. Fullscreen Editor (Asset Store - paid)
- The most established solution (~$15)
- Supports fullscreening any editor window, not just GameView
- Uses Unity's internal `ContainerWindow` API via reflection
- Maintains compatibility across many Unity versions
- Adds toolbar integration and keyboard shortcuts

#### 2. Fullscreen Editor Play Mode Free (Asset Store)
- Simplified free version focused only on play mode
- Uses the `ShowPopup()` approach
- Limited configuration options

#### 3. Fullscreen Anything (Asset Store)
- Newer entry, supports Unity 6
- Generic approach - any window can go fullscreen
- Uses overlay-based UI integration

#### 4. fnuecke's Gist (open source)
```
https://gist.github.com/fnuecke/d4275087cc7969257eae0f939fac3d2f
```
- Clean, minimal ~40-line implementation
- Creates a new `GameView` instance via `ScriptableObject.CreateInstance()`
- Uses `ShowPopup()` for borderless window
- Hides the GameView toolbar via reflection on `showToolbar` property
- Toggle via menu shortcut (Ctrl+Shift+Alt+2)
- No settings, no toast, no play mode integration
- Does not copy Gizmos state — new GameView always starts with Gizmos off

**Key code pattern:**
```csharp
var instance = (EditorWindow)ScriptableObject.CreateInstance(GameViewType);
ShowToolbarProperty?.SetValue(instance, false);
instance.ShowPopup();
instance.position = new Rect(0, 0, Screen.currentResolution.width, Screen.currentResolution.height);
instance.Focus();
```

#### 5. mandarinx's Gist (open source, older)
- Uses `[InitializeOnLoad]` to auto-fullscreen on play
- Retrieves the existing GameView via `GetMainGameView()` reflection
- Repositions and resizes the existing window instead of creating a new one
- Hides toolbar by offsetting Y position by -22px (fragile hack)
- Uses deprecated `playmodeStateChanged` API (pre-2018)
- Gizmos state is preserved (same window instance), but the approach is fragile and deprecated

### Technical Approaches Analyzed

We identified three fundamental strategies for achieving fullscreen:

#### Strategy A: Reposition Existing GameView
Move and resize the user's existing Game view to cover the screen.

| Pros | Cons |
|------|------|
| Simple - no new windows | Destructive - must restore original position/size |
| Same GameView state | Risk of corrupting editor layout |
| No duplicate rendering | Tab bar offset hack is fragile across versions |

**Verdict:** Rejected. The layout restoration risk is unacceptable. If Unity crashes during fullscreen or the restoration logic has a bug, the user's editor layout is corrupted.

#### Strategy B: New GameView via ShowPopup()
Create a second GameView instance and display it as a borderless popup.

| Pros | Cons |
|------|------|
| Non-destructive - original GameView untouched | Requires reflection to access internal GameView type |
| Clean enter/exit - just close the popup | Second GameView renders the game simultaneously |
| ShowPopup() removes all chrome natively | May need platform-specific tweaks for taskbar |
| Can copy settings from original | Domain reload loses static reference |

**Verdict: Chosen.** This is the safest and most reliable approach. The original Game tab is never modified, and cleanup is trivial - just close the popup window.

#### Strategy C: ContainerWindow Manipulation
Use Unity's internal `ContainerWindow` API to make the GameView's container fullscreen.

| Pros | Cons |
|------|------|
| Uses Unity's own window management | Heavily depends on internal APIs |
| Potentially more stable z-ordering | ContainerWindow API changes between versions |
| Native feel | Complex reflection required |
| | Hard to isolate from editor window system |

**Verdict:** Rejected for v0.1. While this is what the paid Fullscreen Editor asset uses, it requires significantly more reflection and version-specific compatibility code. The ShowPopup() approach achieves the same visual result with much less fragility.

---

## Architecture & Implementation

### Package Structure

The package follows Unity Package Manager (UPM) conventions for an editor-only package:

```
unity-fullscreen-play/
├── package.json                    # Old ID (com.shilo.fullscreen-play), only for upgrades
├── Migration/                      # Replaces the old ID with the new package
├── README.md                       # User-facing documentation
├── CHANGELOG.md                    # Version history
├── LICENSE                         # MIT license
├── .gitignore
├── .github/
│   └── workflows/
│       └── release.yml             # Version bump + GitHub Release
└── Package/                        # The UPM package (dev.shilogic.fullscreen-play)
    ├── package.json
    ├── LICENSE
    └── Editor/
        ├── Shilo.FullscreenPlay.Editor.asmdef    # Assembly definition (editor-only)
        ├── FullscreenGameView.cs                 # Core fullscreen window management
        ├── FullscreenPlayController.cs           # Menu items, shortcuts, play mode hooks
        ├── FullscreenPlaySettings.cs             # Settings + preferences UI
        ├── FullscreenToast.cs                    # Toast notification overlay (MD3 flat dark theme)
        ├── PackageUpdater.cs                     # One-click update check via UPM Client API
        ├── I18n.cs                               # File-based internationalization
        └── Locales/
            ├── en.json                           # English translations (base/fallback)
            └── de.json                           # German translations
```

**Why editor-only:** All code runs exclusively in the Unity Editor. The `includePlatforms: ["Editor"]` in the assembly definition ensures none of this code is included in player builds. There is no `Runtime/` folder because the package has zero runtime footprint.

**Why the package is in `Package/`:** see [Decision 6](#decision-6-upm-package-in-a-subfolder).

### Core Components

#### 1. FullscreenGameView.cs - The Engine

This is the core component that creates and manages the fullscreen window. It is a static class with three public methods: `EnterFullscreen()`, `ExitFullscreen()`, and `ToggleFullscreen()`.

**Lifecycle:**

```
EnterFullscreen()
    1. Guard: already fullscreen? not playing? -> abort
    2. Get GameView type via reflection
    3. Calculate target screen rect (DPI-aware)
    4. Create new GameView instance via ScriptableObject.CreateInstance()
    5. Hide toolbar via reflection (showToolbar property)
    6. ShowPopup() -> borderless, chromeless window
    7. Set position to cover full screen
    8. Copy display/resolution settings from existing GameView
    9. [Windows] Apply Win32 popup style + HWND_TOP (non-pinning)
   10. Show toast notification (delayed + brought to top on Windows)
   11. Return focus to GameView for input

ExitFullscreen()
    1. Hide toast
    2. Close the popup window
    3. Clear state
```

**Key reflection points:**
- `typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView")` - accesses the internal GameView type
- `GameViewType.GetProperty("showToolbar", NonPublic | Instance)` - hides the toolbar
- `GameViewType.GetProperty("targetDisplay", ...)` - copies display target
- `GameViewType.GetProperty("selectedSizeIndex", ...)` - copies resolution/aspect settings
- `PlayModeViewType.GetMethod("IsShowingGizmos")` / `SetShowGizmos()` - copies Gizmos visibility
- `GameViewType.GetField("m_Gizmos", ...)` - sets the Gizmos backing field to match toolbar state
- `GameViewType.GetField("m_VSyncEnabled", ...)` - copies VSync toggle state
- `GameViewType.GetField("m_Stats", ...)` - copies Stats overlay state
- `GameViewType.GetField("m_LowResolutionForAspectRatios", ...)` - copies low-res rendering flag (array, cloned)
- `GameViewType.GetField("m_XRRenderMode", ...)` - copies XR mirror blit mode
- `GameViewType.GetField("m_NoCameraWarning", ...)` - copies "No cameras rendering" warning state

#### 2. FullscreenPlayController.cs - The Brain

The `[InitializeOnLoad]` controller wires everything together:

**Play mode integration:**
```
EditorApplication.playModeStateChanged
    -> EnteredPlayMode: if PlayFullscreen enabled, enter fullscreen (delayed 1 frame)
    -> ExitingPlayMode: if fullscreen active, exit fullscreen
```

**Menu items (Tools/ — standard for third-party plugins):**
- `Tools > Fullscreen Play > Auto-Fullscreen on Play` (Ctrl+Shift+F11) - persistent toggle with checkmark
- `Tools > Fullscreen Play > Toggle Fullscreen` (F11) - toggles fullscreen during play (greyed out when not playing)
- `Tools > Fullscreen Play > Check for Update...` - checks for and installs the latest version
- `Tools > Fullscreen Play > Settings...` - opens Preferences panel

**Keyboard handling:**
- **F11** via `[Shortcut("Fullscreen Play/Toggle Fullscreen", KeyCode.F11)]` - Unity's official Shortcuts API, rebindable via Edit > Shortcuts
- **Escape** via `EditorApplication.globalEventHandler` (reflection) - intercepts Escape globally but only acts when fullscreen is active, then calls `Event.Use()` to consume it

**Why both mechanisms for F11:**
F11 is registered via both `[Shortcut]` (for discoverability in Edit > Shortcuts) and `globalEventHandler` (for reliability). The `[Shortcut]` API doesn't fire when the fullscreen GameView captures keyboard input during play mode, so the global handler ensures F11 always works. Escape is only in the global handler since registering it as a `[Shortcut]` would conflict with games that use Escape for pause menus.

**Quit-shortcut safety:**
The fullscreen popup is a separate native window, so platform quit shortcuts are handled differently depending on how the OS delivers them:
- **Alt+F4 (Windows)** sends `WM_CLOSE` to the focused window. Since the popup is its own HWND, Windows closes only the popup — the editor stays open. No code needed.
- **Cmd+W (macOS)** closes the focused window (same pattern as Alt+F4).
- **Cmd+Q (macOS)** and **Ctrl+Q (Linux)** are application-level quit commands — they tell Unity to shut down, bypassing the popup entirely. These are intercepted via `EditorApplication.wantsToQuit`: if fullscreen is active, the handler exits fullscreen and returns `false` to cancel the quit.

**Assembly reload cleanup:**
`AssemblyReloadEvents.beforeAssemblyReload` fires before domain reload (script recompilation, package disable/re-enable). The handler:
1. Unhooks the `globalEventHandler` reflection delegate so it doesn't reference an unloaded assembly
2. Closes any open fullscreen window

This ensures zero stale delegates and zero errors when the package is disabled, re-enabled, or scripts recompile.

**Crash recovery:**
If Unity crashes or is force-killed while fullscreen is active, the popup window can survive in the saved editor layout because static state (`s_FullscreenWindow`) is lost on restart but the serialized window persists. Recovery uses three approaches — the first to succeed cancels the others:
1. **Immediate** — `Cleanup()` runs in the `[InitializeOnLoad]` constructor. This handles managed state (delegates, toast, prefs) and works for mid-session domain reloads, but `EditorWindow.Close()` is silently ignored during cold startup because the window system isn't fully initialized yet.
2. **Update loop** — `EditorApplication.update` retries `CloseOrphanedFullscreenWindows()` each frame for up to 10 frames. This catches the orphan as soon as the editor starts processing frames.
3. **delayCall** — `EditorApplication.delayCall` runs the scan as a guaranteed fallback once the editor is fully active.

`CloseOrphanedFullscreenWindows()` finds all GameView instances and closes any that sit at `(0, 0)` covering the full screen width. The scan only runs when multiple GameView instances exist (the user's docked Game tab plus the orphan), so it never accidentally closes the user's only Game tab.

#### 3. FullscreenPlaySettings.cs - Configuration

Settings are stored in `EditorPrefs` (per-user, not per-project) with the prefix `FullscreenPlay.`:

| Key | Type | Default | Purpose |
|-----|------|---------|---------|
| `PlayFullscreen` | bool | false | Auto-fullscreen on play |
| `Mode` | int (enum) | 0 (FullscreenWindowed) | Fullscreen mode |
| `ShowToast` | bool | true | Show exit instructions overlay |
| `ToastDuration` | float | 3.0 | Toast visibility duration (seconds) |
| `EnableHotkey` | bool | true | F11 hotkey enabled |
| `ShowToastOnRefocus` | bool | true | Re-show toast on window refocus |

The `FullscreenPlaySettingsProvider` class implements a `SettingsProvider` registered at `Preferences/Fullscreen Play`, accessible via Edit > Preferences. It uses standard IMGUI controls (toggles, dropdowns, sliders) with help boxes for contextual guidance. All UI labels and tooltips are localized via `I18n.Tr()`.

**Why EditorPrefs instead of ScriptableObject:** EditorPrefs are simpler for user preferences - no asset file to manage, no accidental version control of personal settings, and they survive project reimports. ScriptableObject settings would be appropriate for project-wide configuration, but fullscreen preferences are inherently per-user.

#### 4. FullscreenToast.cs - Visual Feedback

A `VisualElement` overlay attached to the fullscreen GameView's `rootVisualElement` that displays "Exit fullscreen [F11] [Esc]" at the top-center of the screen. It fades out after the configured duration.

**Rendering (Material Design 3 flat dark theme):**
- Dark surface background (`#1E1E24` at 95% opacity)
- "Exit fullscreen" label followed by flat rounded keycap badges (`[F11]` `[Esc]`), horizontally centered
- Keycaps: slightly elevated surface color, 6px rounded corners, no border or shadow
- Fade: linear alpha reduction from 65% to 100% of duration
- Non-interactive: `pickingMode = PickingMode.Ignore` on all elements
- Localized via `I18n.Tr("exit_fullscreen")`

**Why a VisualElement overlay:** The toast is injected directly into the fullscreen GameView's visual tree via `window.rootVisualElement.Add()`. This avoids creating a separate native window, eliminates focus-stealing issues, and keeps the toast layered naturally above the game content without Win32 z-order management.

#### 5. PackageUpdater.cs - Update Check

Provides a one-click update mechanism accessible via `Tools > Fullscreen Play > Check for Update...`. Uses the GitHub Releases API and Unity's Package Manager Client API:

1. List installed packages to find the current version (`Client.List`)
2. Query `https://api.github.com/repos/.../releases/latest` via `UnityWebRequest` to discover the latest tagged release
3. Compare the installed version against the release tag — if already current, inform the user without modifying the installation
4. If a newer version exists, prompt the user for confirmation before installing
5. Install the specific tagged version via `Client.Add(GitUrl + "#tag")`, ensuring only published releases are installed

The `tag_name` field is extracted from the GitHub API JSON response via simple string search (no external JSON library). A `User-Agent` header is set on the request as required by the GitHub API. In-flight web requests are cleaned up via `AssemblyReloadEvents.beforeAssemblyReload` to prevent native handle leaks during domain reloads. All user-facing strings are localized via `I18n.Tr()`.

#### 6. I18n.cs - Internationalization

File-based internationalization system that loads JSON locale files from `Editor/Locales/{lang}.json`. Supports 14 languages via `SystemLanguage` enum mapping. English (`en.json`) is always loaded as the fallback; the current editor language file is loaded on top, overriding matching keys.

- Detects editor language via `LocalizationDatabase.currentEditorLanguage` (reflection) with `EditorPrefs` fallback
- Implements a minimal JSON parser for flat `{ "key": "value" }` objects (avoids external dependencies)
- `Tr(key)` returns the localized string, falling back to the key itself if not found
- To add a new language: create a JSON file in `Editor/Locales/` named with the language code (e.g. `fr.json`)

### Technical Deep Dive

#### DPI Scaling

Modern displays (4K at 150% scaling, Retina, etc.) create a mismatch between physical pixels and logical points:

```csharp
var res = Screen.currentResolution;  // Physical pixels (e.g., 3840x2160)
float scale = EditorGUIUtility.pixelsPerPoint;  // e.g., 1.5 for 150%
float w = res.width / scale;   // Logical points (e.g., 2560)
float h = res.height / scale;  // Logical points (e.g., 1440)
```

`EditorWindow.position` operates in logical points (scaled coordinates), while `Screen.currentResolution` returns physical pixels. Dividing by `pixelsPerPoint` gives the correct rect for the window position.

The Win32 `SetWindowPos` call reverses this: it needs physical pixels, so we multiply back by the scale factor.

#### Windows Native Integration

On Windows, `ShowPopup()` alone may not cover the taskbar. We use Win32 P/Invoke to ensure full coverage:

```csharp
// Remove all window chrome
SetWindowLong(hwnd, GWL_STYLE, WS_POPUP | WS_VISIBLE);

// Place at top of z-order (covers taskbar) without pinning permanently
SetWindowPos(hwnd, HWND_TOP, x, y, w, h, SWP_SHOWWINDOW);
```

`HWND_TOP` (not `HWND_TOPMOST`) is used deliberately. `HWND_TOPMOST` would pin the window above everything permanently, blocking alt-tab and other windows. `HWND_TOP` places it at the top of the z-order once — it covers the taskbar on initial show, but alt-tab works normally to bring other windows in front.

This is wrapped in `#if UNITY_EDITOR_WIN` so it compiles cleanly on macOS/Linux, where `ShowPopup()` alone is sufficient.

#### GameView Settings Copying

When creating a new GameView instance, it starts with default settings (Display 1, Free Aspect). To match the user's existing Game tab configuration, we copy settings via reflection:

- **targetDisplay** - which camera display to render (Display 1, 2, etc.)
- **selectedSizeIndex** - which resolution/aspect ratio preset is selected
- **Gizmos visibility** - whether Gizmos (colliders, icons, etc.) are drawn over the game
- **VSync** - whether vertical sync is enabled in the Game view
- **Stats overlay** - whether the rendering statistics overlay (FPS, batches, triangles) is shown
- **Low Resolution Aspect Ratios** - whether the Game view renders at 1x resolution on HiDPI/Retina displays (bool array, cloned to avoid shared reference)
- **XR render mode** - which eye/mirror blit mode is used for XR/VR projects
- **No Camera Warning** - whether the "No cameras rendering" warning is displayed

Gizmos copying involves two levels: `m_Gizmos` on `GameView` (the toolbar toggle's backing field) and `SetShowGizmos()` on the `PlayModeView` base class (what the renderer reads). Both are set so the fullscreen view's Gizmos state matches the source Game tab exactly. All other fields are copied directly via a shared `CopyField()` helper that uses `GameViewType.GetField()` with null-check fallback. The `m_LowResolutionForAspectRatios` array is cloned to prevent the two GameView instances from sharing a reference.

This ensures the fullscreen view renders identically to what the user was seeing in their Game tab.

#### Domain Reload & Package Disable Safety

When Unity recompiles scripts or a package is disabled, a domain reload occurs — all managed static state is reset. The package handles this in two phases:

**Before reload** (`AssemblyReloadEvents.beforeAssemblyReload`):
1. Unhook the `globalEventHandler` reflection delegate (prevents stale delegate references)
2. Close the fullscreen popup window if open

**After reload** (`[InitializeOnLoad]` static constructor):
1. Re-subscribe managed events (`playModeStateChanged`, `wantsToQuit`)
2. Re-hook the `globalEventHandler`
3. If not in play mode, call `FullscreenGameView.Cleanup()` to clear managed state, then schedule orphan window cleanup via `update` loop and `delayCall` (see "Crash recovery" above)

This two-phase approach ensures:
- **Package disable:** `beforeAssemblyReload` runs, cleans up all external state, then the assembly unloads cleanly. No stale delegates or visual elements remain.
- **Package re-enable:** `[InitializeOnLoad]` runs fresh in the new domain. All state starts clean.
- **Script recompilation:** Both phases run in sequence — cleanup then re-init. No accumulation of duplicate handlers.
- **Hard crash or force-kill:** The before-reload phase never runs, but the after-reload phase on the next startup detects and closes orphaned fullscreen windows.

---

## Design Decisions

### Decision 1: New Window vs. Reposition Existing

**Chose: New window.**

Creating a second GameView instance is non-destructive. The user's editor layout is never modified. If anything goes wrong (crash, bug, power loss), the original Game tab is exactly where it was. This is the single most important design decision in the package.

The tradeoff is that two GameView instances render simultaneously, using slightly more GPU. In practice this is negligible - the editor was already rendering the Game tab, and the second instance shares the same render pipeline.

### Decision 2: ShowPopup() vs. ContainerWindow

**Chose: ShowPopup().**

`ShowPopup()` is a public, documented API that creates a borderless window. The internal `ContainerWindow` approach used by some paid plugins gives more control but requires extensive reflection that breaks across Unity versions. Since our goal is simply "borderless window at screen size," ShowPopup() achieves this directly.

### Decision 3: EditorPrefs vs. ScriptableObject for Settings

**Chose: EditorPrefs.**

Fullscreen preferences are per-user, not per-project. A developer might want F11 enabled while their colleague doesn't. EditorPrefs stores per-machine and doesn't pollute the project's Assets folder or version control.

### Decision 4: [Shortcut] API for F11, globalEventHandler for Escape

**Chose: Hybrid approach.**

The `[Shortcut]` attribute integrates with Unity's Shortcuts Manager, making F11 discoverable and rebindable. This is ideal for a persistent, user-configurable hotkey.

Escape cannot use `[Shortcut]` because it would globally intercept Escape in all contexts, breaking games that use Escape for pause menus, etc. The `globalEventHandler` approach (via reflection on `EditorApplication`) lets us intercept Escape only when fullscreen is active and consume the event so the game never sees it.

### Decision 5: Toast as VisualElement Overlay

**Chose: VisualElement overlay on the fullscreen GameView.**

The toast is injected into the fullscreen GameView's `rootVisualElement`, not rendered as a separate native window. This eliminates focus-stealing (no need to return focus to the GameView after showing the toast) and avoids platform-specific z-order management. The overlay is positioned at the top-center (like browser fullscreen notifications) and auto-fades to avoid obstructing the game. All elements use `pickingMode = PickingMode.Ignore` so the toast is non-interactive and never intercepts game input.

### Decision 6: UPM Package in a Subfolder

**Chose: `Package/` for the package, and a bridge package at the root.**

```
https://github.com/Shilo/unity-fullscreen-play.git?path=/Package
```

Up to v0.6.0 the package was at the root with the ID `com.shilo.fullscreen-play`. The updater in those versions calls `Client.Add` with the root URL. If the root had the new ID, Unity would install it next to the old package, and two assemblies named `Shilo.FullscreenPlay.Editor` stop the whole project from compiling.

So the root keeps the old ID and Unity updates it in place. Its `Migration/` script then calls `Client.AddAndRemove` once, which adds `dev.shilogic.fullscreen-play` and removes the old ID in the same request. If that fails, the old ID keeps working and the console shows the manual step.

Both `package.json` files must have the same version, because the script installs the tag that matches its own version. The release workflow does this.

---

## Platform Support

| Platform | Fullscreen Windowed | Exclusive Fullscreen | Taskbar Coverage |
|----------|-------------------|---------------------|-----------------|
| Windows | Full support | Planned (not in v0.1) | Win32 HWND_TOP |
| macOS | ShowPopup() only | Not planned | Native handling |
| Linux | ShowPopup() only | Not planned | Native handling |

Windows receives the most attention because:
1. It's the primary development platform for most Unity developers
2. The taskbar doesn't auto-hide for popup windows without Win32 intervention
3. Exclusive fullscreen via `ChangeDisplaySettings` is a Windows-specific API

macOS and Linux rely on `ShowPopup()` alone. On macOS, popup windows typically cover the dock. On Linux, behavior varies by window manager but is generally correct.

---

## Known Limitations & Edge Cases

### Domain Reload During Play Mode
If scripts are recompiled while fullscreen is active, the popup window will close and the static state will be reset. The user needs to re-enter fullscreen manually. This is an inherent limitation of Unity's domain reload system.

### Multi-Monitor
Currently targets the primary monitor (position 0,0). The screen rect calculation uses `Screen.currentResolution` which returns the primary display's resolution. Multi-monitor targeting (fullscreen on a secondary display) is a planned future feature.

### Cursor Lock
Games using `Cursor.lockState = CursorLockMode.Locked` will lock the cursor in the fullscreen window. Pressing Escape may first unlock the cursor (Unity's default behavior) before a second Escape exits fullscreen. This is consistent with built game behavior.

### Alt-Tab
Alt-tabbing while fullscreen works normally — other windows come to the front. The fullscreen window remains open in the background. The user can alt-tab back or press F11/Esc to exit. `HWND_TOP` (not `HWND_TOPMOST`) is used so the window doesn't pin above everything.

### Exclusive Fullscreen
The `FullscreenMode.ExclusiveFullscreen` enum value exists in code but is not yet implemented. The Fullscreen Mode dropdown in Preferences is disabled (greyed out), locked to `FullscreenWindowed`. Any stale `ExclusiveFullscreen` pref saved from a prior version is auto-reverted on startup.

**Why it's deferred:** Exclusive fullscreen requires calling Win32 `ChangeDisplaySettings` to change the monitor's actual resolution — the same thing a built game does when running in exclusive mode. The risk in the editor context is that if anything goes wrong (Unity crash, unhandled exception, editor freeze), the display stays at the changed resolution. The user would need to manually revert via Windows display settings or wait for the OS timeout. In a built game this is expected; in an editor plugin it could trash the developer's workspace mid-session.

**What safe implementation would require:**
- Save original display settings via `EnumDisplaySettings` before changing
- Restore on every exit path: fullscreen exit, play mode stop, domain reload, `beforeAssemblyReload`, and editor quit
- A watchdog timer (separate thread or Win32 timer) that auto-restores if the main thread becomes unresponsive
- Graceful handling of multi-monitor setups where only one display changes resolution
- Windows-only behind `#if UNITY_EDITOR_WIN` (macOS/Linux have no equivalent editor-safe API)

### GameView Toolbar Property
The `showToolbar` property accessed via reflection is internal to Unity and may change or be removed in future versions. If the property is not found, the toolbar will simply remain visible - the fullscreen experience still works, just with a small toolbar at the top.

---

## Release Infrastructure

### GitHub Actions Workflow

The `release.yml` workflow automates version management:

1. **Trigger**: Manual dispatch (`workflow_dispatch`)
2. **Version bump**: Reads current version from `package.json`, increments the minor version, resets patch to 0, and writes it to both `package.json` files
3. **Commit**: Creates a `chore: bump version to X.Y.Z` commit
4. **Tag**: Creates a `vX.Y.Z` Git tag
5. **Release**: Creates a GitHub Release with:
   - Optional notes from the workflow input
   - Install URL with version pin: `https://github.com/.../unity-fullscreen-play.git?path=/Package#vX.Y.Z`
   - Auto-generated release notes from commit messages since last tag

This enables a one-click release process that keeps `package.json`, Git tags, and GitHub Releases in sync.

### Version Pinning for Users

UPM Git dependencies support version pinning via Git tags:
```
https://github.com/Shilo/unity-fullscreen-play.git?path=/Package#v0.7.0
```

Without a tag, Unity resolves `HEAD` of the default branch, which may include unreleased changes. The release workflow ensures every published version has a corresponding tag.

---

## Summary

**Unity Fullscreen Play** solves the gap between Unity Editor's Play Maximized mode and true fullscreen by creating a borderless popup GameView window that covers the entire screen.

**The approach is deliberately conservative:**
- Uses `ShowPopup()` (public API) instead of internal `ContainerWindow` manipulation
- Creates a new window instead of modifying the existing Game tab
- Settings stored in EditorPrefs (per-user, not per-project)
- Platform-specific code isolated behind `#if` directives
- Graceful fallbacks when reflection targets are missing

**The implementation is focused:**
- 6 C# files + 2 JSON locale files, plus one migration script for the old ID
- Zero runtime footprint (editor-only assembly)
- No dependencies beyond Unity itself
- Installs via a single Git URL

**What it achieves:**
- True fullscreen game testing without building
- Familiar UX (Esc/F11, toast notification like browser fullscreen)
- Configurable behavior through Unity's native Preferences UI
- Rebindable hotkey through Unity's native Shortcuts Manager
- One-click update check via the Tools menu
- Safe cleanup on play mode exit, domain reload, and editor restart
- Forward-compatible: every reflection point silently no-ops on failure

The package prioritizes reliability and simplicity over feature count. Future versions may add multi-monitor support and true exclusive fullscreen mode.
