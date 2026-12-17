# DesktopBar & DesktopBarTests

A lightweight native 64-bit C# (.NET Framework 4.8 / WinForms + Win32) multi-monitor transparent top desktop toolbar with real-file OLE drag-and-drop, bidirectional desktop sync, and an automated unit test suite (`tests/DesktopBarTests.cs`).

## Features

- **Per-monitor auto-hide top bar**: Supports mixed-DPI monitors (`PerMonitorV2`) and negative monitor coordinates with corner anti-accidental-trigger gaps and true-fullscreen suppression.
- **Transparent wallpaper-following rendering**: Uses `WS_EX_LAYERED` + `UpdateLayeredWindow` (`Format32bppPArgb`) with configurable background opacity (`0%` default) and rounded capsule/pill styling (`UiEffects`) with ~60fps expand/collapse and hover transitions.
- **Icon labels & frosted hover detail card**: Displays shadowed truncated file names below icons (`ShowLabels`, toggleable in Settings) and a click-through rounded detail card (`HoverCardForm`) showing full name, file type, size/item count, and modified timestamp on hover.
- **Direct 1-step real-file OLE drag-and-drop**: Uses `SHDoDragDrop` + `IShellItemArray::BindToHandler(BHID_DataObject)` to drag real files (`.docx`, `.pdf`, folders, shortcuts, etc.) directly into any target application, or into toolbar folders / reorder slots.
- **Bidirectional Desktop sync**: Real-time `FileSystemWatcher` monitoring Desktop items and moving deleted items safely to the Windows Recycle Bin.
- **Automated unit test suite**: `51` unit tests in `tests/DesktopBarTests.cs` covering config, filtering, file operations, multi-monitor geometry, hover details, and UI clamping.

## Build & Run

Requires built-in .NET Framework 4.8 C# compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`):

```powershell
# Build DesktopBar.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Run DesktopBarTests unit test suite (DesktopBarTests)
powershell -NoProfile -ExecutionPolicy Bypass -File .\run_tests.ps1
```

Optional startup helper:
- `start_desktopbar.vbs` launches `DesktopBar.exe` silently without a console window.
- `stop_desktopbar.ps1` gracefully stops running `DesktopBar` instances before rebuilding.
