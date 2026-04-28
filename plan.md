# BiteEdit v0 Plan

## Goal

Build a small Windows desktop app for scanning, monitoring, and editing memory values in a user-selected local process. The v0 should cover the practical memory-editing workflow without bundled offers, installers, drivers, scripting, injection, anti-cheat bypasses, or unrelated tooling.

## Product Scope

### Core Workflow

1. Select a running process from a searchable process list.
2. Attach with the minimum required process access rights.
3. Run an initial value scan over readable committed memory regions.
4. Narrow results with follow-up scans.
5. Add addresses to a watch list.
6. Monitor watched values live.
7. Edit watched values.
8. Optionally freeze selected watched values by periodically writing the chosen value.

### Supported Data Types

v0 should support:

- `Int8`, `UInt8`
- `Int16`, `UInt16`
- `Int32`, `UInt32`
- `Int64`, `UInt64`
- `Float32`
- `Float64`
- `Bool`
- Raw bytes, expressed as hex

String scans can wait until after v0 unless the first implementation is already clean enough to add ASCII and UTF-16 safely.

### Scan Modes

Initial scan:

- Exact value
- Unknown initial value

Follow-up scans:

- Exact value
- Changed
- Unchanged
- Increased
- Decreased
- Increased by amount
- Decreased by amount

v0 does not need pointer scanning, structure dissecting, code injection, hotkeys, Lua/script support, or trainer generation.

## Guardrails

The app should be built as a local debugging-style utility, not a bypass or stealth tool.

- Attach only to a process explicitly selected by the user.
- Do not auto-attach to process names.
- Do not inject DLLs, allocate remote executable memory, patch code caves, or manipulate threads.
- Do not include kernel drivers.
- Do not attempt to bypass anti-cheat, DRM, protected process light, sandboxing, or OS security boundaries.
- Fail clearly when permissions are insufficient.
- Show process name, PID, architecture, and path before attaching.
- Prefer read-only access until the user edits or freezes a value.

## Platform And Stack

### v0 Target

- Windows 10/11
- x64 app
- Local user session processes

### Suggested Stack

- C# with .NET 8
- WPF for the UI
- MVVM-style separation, kept light
- P/Invoke wrapper around Windows APIs
- SQLite only if persisted address tables are added; otherwise JSON files are enough

WPF is a pragmatic v0 choice because it is stable, easy to ship as a self-contained Windows app, and avoids WinUI packaging friction.

## Windows API Surface

Process discovery:

- `EnumProcesses` or .NET `Process.GetProcesses`
- `QueryFullProcessImageName`
- `IsWow64Process2`

Attach and access:

- `OpenProcess`
- `CloseHandle`
- Access rights:
  - Read scan: `PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ`
  - Edit/freeze: add `PROCESS_VM_WRITE | PROCESS_VM_OPERATION`

Memory map:

- `VirtualQueryEx`
- Include committed readable regions.
- Skip `PAGE_NOACCESS`, `PAGE_GUARD`, and executable-only regions unless a user explicitly enables advanced filters later.

Memory IO:

- `ReadProcessMemory`
- `WriteProcessMemory`

## Architecture

### Modules

- `ProcessService`
  - Lists processes.
  - Resolves process metadata.
  - Opens and closes process handles.

- `MemoryMapService`
  - Enumerates memory regions.
  - Applies protection and type filters.

- `MemoryReader`
  - Reads memory chunks.
  - Handles partial reads.
  - Converts bytes into typed values.

- `MemoryWriter`
  - Writes typed values.
  - Verifies writes by reading back.

- `ScanSession`
  - Owns current target process, data type, scan mode, and result set.
  - Stores previous values when needed for changed/increased/decreased scans.
  - Supports cancellation and progress reporting.

- `WatchList`
  - Tracks user-selected addresses.
  - Polls current values.
  - Handles edits and frozen values.

- `ProjectStore`
  - Saves and loads watch lists as JSON.
  - Stores process identity metadata but never auto-attaches.

### Data Model

`MemoryRegion`

- Base address
- Size
- State
- Protection
- Type

`ScanResult`

- Address
- Current value bytes
- Previous value bytes
- Region metadata

`WatchEntry`

- Label
- Address
- Data type
- Display format
- Current value
- Frozen value
- Is frozen

## UI Plan

### Main Layout

Left pane:

- Process picker
- Attach/detach button
- Process metadata

Center pane:

- Scan controls
- Data type selector
- Scan mode selector
- Value input
- First scan / next scan / stop buttons
- Progress indicator
- Results table

Right pane:

- Watch list
- Current values
- Edit controls
- Freeze toggle
- Remove button

### Results Table Columns

- Address
- Current value
- Previous value
- Region protection
- Region type

### Watch List Columns

- Label
- Address
- Type
- Value
- Frozen

## Scan Implementation

### Initial Exact Scan

1. Enumerate memory regions.
2. Filter to committed readable pages.
3. Read each region in chunks.
4. Search for the typed byte representation of the requested value.
5. Store matching addresses and current bytes.

### Unknown Initial Scan

1. Enumerate and read committed readable pages.
2. Store address and current bytes at data-type stride.
3. Cap result count or memory usage.
4. Require follow-up scans to narrow the set.

### Follow-Up Scan

1. Re-read addresses from the current result set.
2. Decode previous and current typed values.
3. Apply the selected comparison.
4. Keep matching results.
5. Replace previous value bytes with current value bytes.

### Chunking

- Default read chunk: 1-8 MB.
- Do not assume an entire region can be read at once.
- Handle partial reads by splitting into smaller reads.
- Preserve overlap bytes between chunks for multi-byte exact scans.

## Monitoring And Editing

### Watch Polling

- Default poll interval: 250 ms.
- Pause polling while a process is detached.
- Mark unreadable addresses instead of removing them.
- Let the user manually refresh.

### Editing

- Validate input against the selected data type.
- Convert to bytes using target endianness. Windows user-mode targets are little-endian.
- Write only the exact byte width for the selected type.
- Read back and show whether the write stuck.

### Freezing

- Store a frozen byte value per watch entry.
- Periodically write frozen values on the polling timer.
- Disable freeze automatically if writes repeatedly fail.
- Make frozen entries visually distinct.

## Error Handling

Handle these cases explicitly:

- Process exits after attach.
- Access denied.
- Target is protected.
- Architecture mismatch.
- Region becomes unreadable during scan.
- Partial reads.
- Invalid value input.
- Write succeeds but read-back differs.

Errors should be shown in the UI without crashing the scan session.

## Performance Targets

v0 targets should be modest but usable:

- Attach/detach should feel instant.
- Initial exact scan over a typical desktop process should stream progress.
- Follow-up scans over existing results should be responsive.
- UI should remain responsive during scans.

Implementation requirements:

- Run scans on background tasks.
- Use cancellation tokens.
- Report progress by region count and bytes scanned.
- Avoid storing huge byte arrays for every region after exact scans.
- Put a configurable cap on unknown-initial scan result memory.

## Persistence

v0 can use JSON project files:

```json
{
  "version": 1,
  "target": {
    "processName": "example.exe",
    "path": "C:\\Example\\example.exe",
    "architecture": "x64"
  },
  "watchEntries": []
}
```

Do not auto-attach when loading a project. Show the saved target metadata and let the user choose a currently running process.

## Testing Plan

### Test Target App

Create a tiny local test process that exposes known values in memory:

- A changing `Int32`
- A changing `Float32`
- A stable `Double`
- A writable `UInt64`
- A byte array with known hex

This gives deterministic scan/edit tests without attaching to third-party software.

### Unit Tests

- Data type parsing and formatting
- Byte conversion
- Comparison modes
- Region filtering
- JSON project load/save

### Integration Tests

- Attach to the test target.
- Exact scan finds known values.
- Changed/increased/decreased scans narrow results.
- Edit writes a new value.
- Freeze restores a changed value.
- Process exit is handled cleanly.

## Milestones

### Milestone 1: Skeleton

- Create .NET solution.
- Add WPF app.
- Add process list UI.
- Add attach/detach lifecycle.
- Show target process metadata.

### Milestone 2: Read-Only Memory Scan

- Enumerate memory regions.
- Read committed readable memory.
- Implement exact scans for fixed-width numeric types.
- Show results with cancellation and progress.

### Milestone 3: Follow-Up Scans

- Store scan session state.
- Implement changed/unchanged/increased/decreased scans.
- Add unknown initial value scan with memory cap.

### Milestone 4: Watch List

- Add result-to-watch flow.
- Poll watched addresses.
- Display current typed values.
- Handle unreadable addresses.

### Milestone 5: Editing And Freezing

- Add typed value editing.
- Add write verification.
- Add freeze toggle and frozen-value loop.
- Fail gracefully on denied writes.

### Milestone 6: Persistence And Polish

- Save/load watch lists as JSON.
- Add basic settings.
- Add test target app.
- Add focused unit and integration tests.
- Package as a self-contained Windows build.

## v0 Done Criteria

- User can attach to a selected local process.
- User can scan for at least `Int32`, `UInt32`, `Float32`, and `Float64`.
- User can narrow scan results with at least exact, changed, unchanged, increased, and decreased comparisons.
- User can watch addresses live.
- User can edit watched values.
- User can freeze watched values.
- App remains responsive during scans.
- App handles process exit and access denied cases cleanly.
- A local test target proves scan, edit, and freeze behavior.

## Later Ideas

- Pointer scan.
- Pointer path watch entries.
- ASCII and UTF-16 string scans.
- Array-of-bytes scans with wildcards.
- Memory region filter UI.
- Hotkeys.
- Signed releases.
- Plugin-free portable zip distribution.
- Cross-platform Linux support using `/proc/<pid>/mem`, gated behind a separate design.
