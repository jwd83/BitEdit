# BitEdit

A small, focused memory scanner and editor for local Windows processes.

![BitEdit](screenshot.png)

## Overview

BitEdit is a lightweight desktop utility for scanning, watching, and editing values in the memory of a running Windows process. It is built as a transparent debugging-style tool: attach to a process you select, scan readable regions, narrow results, and edit or freeze values from a watch list.

It deliberately does **not** inject DLLs, allocate executable memory, patch code, manipulate threads, or attempt to bypass anti-cheat or DRM. It is a local utility, not a stealth tool.

## Features

- **Process picker** with PID, architecture, status, and full image path
- **Read-only attach by default**, with explicit upgrade to read/write when editing
- **Typed scans** for `Int8`/`UInt8`, `Int16`/`UInt16`, `Int32`/`UInt32`, `Int64`/`UInt64`, `Float32`, `Float64`, `Bool`, and raw hex bytes
- **Initial scan modes:** exact value, unknown initial value
- **Follow-up scans:** exact, changed, unchanged, increased, decreased, increased by, decreased by
- **Live watch list** with polling, manual refresh, value editing, and freeze
- **JSON project files** for saving and reloading watch lists (no auto-attach)
- **Cancellable, progress-reporting** background scans that keep the UI responsive

## Requirements

- Windows 10 or 11 (x64)
- .NET 8 SDK to build from source
- Sufficient privileges to open the target process (the app surfaces access-denied errors clearly)

## Build

```sh
dotnet build BitEdit.sln -c Release
```

## Run

```sh
dotnet run --project src/BitEdit.App
```

## Publish (self-contained)

```sh
dotnet publish src/BitEdit.App -c Release -r win-x64 --self-contained true -o publish/BitEdit
```

The output is a portable folder containing `BitEdit.App.exe` with the .NET runtime bundled.

## Usage

1. Pick a process from the left pane and review its name, PID, architecture, and path.
2. Click **Attach Read-Only**.
3. In the center pane, choose a data type and scan mode, enter a value, and click **First Scan**.
4. Refine with **Next Scan** using comparisons like changed, increased, or decreased.
5. Add interesting addresses to the watch list on the right.
6. Edit a value with **Write**, or hold a value in place with **Freeze**.

## Project Structure

```
src/
  BitEdit.App/         WPF UI (MVVM)
  BitEdit.Core/        Process, memory, scan, and watch services
  BitEdit.TestTarget/  Local app exposing known values for testing
  BitEdit.Tests/       Unit and integration tests
```

## Scope and Non-Goals

BitEdit is intended as a debugging and learning tool for processes you own or are authorized to inspect. The following are explicitly out of scope:

- Kernel drivers
- DLL injection, code caves, or remote thread manipulation
- Anti-cheat, DRM, or protected-process bypasses
- Auto-attach by process name
- Pointer scanning, scripting, or trainer generation (may be considered later)

Use BitEdit only on software you have permission to inspect or modify.

## License

[Apache License 2.0](LICENSE)
