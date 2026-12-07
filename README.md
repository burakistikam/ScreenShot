# ScreenShot

A small, local-first screenshot and annotation app for Windows, inspired by Lightshot's quick capture workflow. ScreenShot processes captures locally. It has no account system, screenshot upload service, or app-level telemetry.

**v0.4.4 — Windows preview.** Windows x64. Both the installer and portable build include the .NET runtime.

## Install or update

Download **ScreenShot-0.4.4-Setup.exe** from [GitHub Releases](https://github.com/burakistikam/ScreenShot/releases/tag/v0.4.4) and run it. Setup installs for your Windows account without administrator rights. Desktop shortcut and background startup at Windows sign-in are selectable during installation. Start Menu access is always added.

To update, exit ScreenShot from its tray menu, then run the newer Setup.exe. Setup reuses the existing installation folder and keeps your shortcut/settings. It asks you to close ScreenShot if it is still running, so an unfinished capture is not forcibly discarded. Updates are downloaded manually; there is no automatic update checker.

Uninstall through Windows **Settings → Apps → Installed apps → ScreenShot**. Uninstall removes the installed program and its shortcuts, but keeps your saved screenshots and your preferences. Preferences remain in `%LOCALAPPDATA%\ScreenShot`.

The app and installer are unsigned, so Windows may show an unknown-publisher warning. The portable ZIP remains available: extract it and run `ScreenShot.exe`.

![Editor preview using synthetic sample content](docs/images/editor.png)

## Capture and annotate

1. Start ScreenShot. Press **Print Screen** or click **Capture screenshot**.
2. Drag over the area to capture. Resize its edges/corners as needed.
3. Use **Arrow**, **Pen**, **Line**, **Box**, **Highlight**, or **Text**. Click an annotation with **Eraser** (E), or hold the left mouse button and drag across several annotations. Ctrl+Z restores everything removed in one stroke.
4. **Ctrl+C** copies the annotated image; **Ctrl+S** saves PNG, JPEG or PDF. Choose **PDF / Print** (Ctrl+P) to open the capture in your Windows default PDF app, then print from there. **Esc** cancels.

The **Move** tool selects existing annotations. Drag to move them, **Delete** to remove, or double-click text / press **F2** to edit it. Drag an empty part of the selection with Move to reposition the crop. Color and width controls apply to the selected annotation, or to future marks. Text wraps; **Enter** or **Apply** commits it, **Shift+Enter** adds a new line, and **Esc** or **Cancel** discards the edit. **Ctrl+S** applies active text before saving. **Ctrl+Z** undoes, **Ctrl+Y** or **Ctrl+Shift+Z** redoes. **Ctrl+A** selects the full virtual desktop. Reselect changes the crop without deleting annotations.

Click the shortcut on the home screen to assign a new key combination. Single keys (including letters, numbers, function keys and Scroll Lock) and key combinations are accepted. Single-key shortcuts also capture while typing in other apps; a dedicated mouse-mapped key such as Scroll Lock avoids that. Re-recording the current shortcut confirms it without starting a capture. Esc cancels and Tab navigates the recorder. Raw mouse-button binding is not implemented; DPI-only buttons must emit a supported keyboard key through their mouse software. If Print Screen is occupied, the app tries **Ctrl+Shift+S** and reports the fallback; you can choose another shortcut. It does not change Windows settings. Closing the home window leaves the tray icon running; **tray → Exit** quits. The installer offers a startup shortcut, selected by default. Clear the startup option during setup to disable it. Launch `ScreenShot.exe --background` to start in the notification area without opening the home window; a shortcut with this argument can be placed in the Windows Startup folder. A second background launch leaves the running app undisturbed.

## Privacy and local storage

- **Capture and edit.** ScreenShot keeps the captured desktop and annotations in memory while you edit. **Save** writes the selected area to the file you choose.
- **Copy.** The annotated image goes to the Windows clipboard. Clipboard history, device sync and other apps with clipboard access follow your Windows settings.
- **PDF / Print.** ScreenShot writes the annotated selection to a temporary PDF in `%TEMP%\ScreenShot\PdfPreviews` and opens it in your default PDF viewer. The viewer and printer handle the document from there. On app startup and each time you use **PDF / Print**, ScreenShot tries to delete its previews last modified more than 24 hours ago. Files still in use may remain until a later cleanup. If you stop using or uninstall ScreenShot, remaining previews can stay on disk. To remove them yourself, close the viewer and delete the unwanted previews from that folder.
- **Settings and diagnostics.** Preferences are stored in `%LOCALAPPDATA%\ScreenShot\settings.json`. A size-limited local `capture.log` in the same directory records timestamps, desktop dimensions, capture status and errors. It contains no image pixels. Windows error reporting and any storage or sync used by your PDF viewer are controlled separately from ScreenShot.

## Bundled .NET licenses

The installer and portable ZIP include the runtime license files and third-party notices in `licenses/dotnet/`. Windows-specific components have additional terms. Microsoft's [.NET licensing guide for Windows](https://github.com/dotnet/core/blob/main/license-information-windows.md) identifies the single-file runtime and native WPF components covered by the [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm) and the WPF shader compiler covered by the [Windows SDK License](https://learn.microsoft.com/legal/windows-sdk/license).

## Build

Install the **.NET 10 SDK** on Windows. Then:

```powershell
./scripts/build.ps1             # release build + core and WPF rendering tests
./scripts/build.ps1 -Publish    # also creates the versioned portable ZIP in artifacts/
./scripts/build.ps1 -Installer -InnoCompiler 'C:\path\to\ISCC.exe' # also builds Setup.exe with Inno Setup 6
dotnet run --project src/ScreenShot
```

The projects have no third-party runtime packages. WPF handles UI/drawing, Win32 handles global shortcuts and desktop positioning, and Windows Forms supplies the tray icon and color picker.

Optional Windows integration/preview check:

```powershell
dotnet run --project tests/ScreenShot.IntegrationTests -- --window-smoke --previews
```

This briefly opens a synthetic overlay and verifies its physical HWND bounds. Preview images use synthetic content, not a real desktop screenshot.

## Current validation and limits

Automated coverage includes reversed/clamped selections, small selections, movement, immutable undo/redo history, independent style changes, capture-loss cancellation, text wrapping (including unbroken URLs), all tool rendering, crop pixel/dimension checks, and PNG/JPEG round trips. A real HWND positioning smoke check passed on the development machine; the app launched and exposed its dashboard controls.

Live desktop testing verified area selection, arrow and text annotation, undo/redo, and PNG export on the capture-fix build. The 0.3.2 installed build passed live shortcut recording checks: standalone A, re-recording the existing A binding without capture, then switching to Scroll Lock. Clipboard acceptance and physical Print Screen forwarding over RDP remain open. For 0.3.3, contextual controls and selection semantics passed regression checks; rendered normal/small/recording layouts were inspected and installed dashboard controls were read back. The final capture input retry was blocked by Windows input access. Actual multi-monitor mixed-DPI operation, clipboard contention, and HDR hardware have **not** been manually qualified. The current capture backend is SDR GDI; protected/video surfaces and secure desktops may appear black or fail. The overlay cancels if the display configuration changes. This first build is unsigned.

The compact editor shows contextual Thickness or Font size (in pixels), hides unused controls for Move/Highlight, and separates editing from Copy/Save. Tool and color selection states are exposed to assistive technology. The home screen has a compact shortcut row with Change; typing warnings only appear after assigning an unmodified letter or number. The editor has vector icons, quick color swatches and tool keys: **V** Move, **A** Arrow, **P** Pen, **L** Line, **R** Box, **H** Highlight, **T** Text. Reopening the executable brings the running app forward instead of creating another instance.

Link sharing, OCR, scrolling capture and recording are outside this version's scope.

PDF export saves the annotated crop as one borderless page, preserving its aspect ratio and original pixels with lossless compression. Choose **PDF document** in the Save dialog. No PDF printer is required.
