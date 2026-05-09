# CLI Design

This document describes the implemented WpfPilot CLI that an LLM agent can call
to inspect and optionally interact with a running WPF application. Normal
commands run once, print a machine-readable response, and exit. The target
application continues running after the CLI exits.

Working name: `WpfPilot.Cli.exe`

Running the CLI with no arguments displays the root help, the same as
`--help`.

See [Architecture](Architecture.md) for the implemented CLI classes and WpfPilot
changes. See [Milestones](Milestones.md) for the completion checklist. See
[LLM Agent Usage](LLMAgentUsage.md) for a concise, token-conscious operational
guide. See [Defaults Config](DefaultsConfig.md) and
[Defaults Config CLI Management](DefaultsConfigCommands.md) for configurable
CLI defaults. See [Drag and Drop Support Design](DragDropDesign.md) for the
framework-first drag/drop design and later CLI command shape.

## Goals

- Attach to an already-running WPF process by PID, process name, or window
  title.
- Return visual tree information in a stable JSON envelope that is easy for an
  LLM agent to parse.
- Support common inspection workflows: list candidate processes, fetch a tree,
  find elements, inspect a node, list properties, capture screenshots, and wait
  for an element to appear.
- Support explicit action workflows that mirror what WpfPilot tests can do:
  click, right-click, double-click, focus, type text, send key presses, set
  properties, raise routed events, and invoke narrowly scoped code.
- Keep inspection commands read-only by default. Mutating commands must be
  explicit and visible in command names or options.
- Exit after each one-shot command and use exit codes that automation can
  interpret. Streaming commands are explicitly long-lived.
- Reuse an injected payload between CLI runs so repeated CLI calls do not need
  to reinject the target application.
- Keep the target-side pipe listener installed and idle. Expensive sending work
  starts only when a client asks for it and stops when the client asks or
  disconnects.
- Keep the existing test-facing `AppDriver` behavior stable unless a caller opts
  into the reusable CLI session path.

## Non-Goals

- A persistent interactive shell.
- Uncontrolled background streaming. A long-running stream is allowed only while
  a client has explicitly subscribed and remains connected.
- Unrestricted arbitrary code execution by default. The CLI can expose invoke
  support, but it should be opt-in and clearly separated from normal inspection.
- A separate long-running helper process. Reuse should happen through the target
  app's injected payload listener.
- Stable identifiers across app restarts. WpfPilot `TargetId` values are
  process-local object identities.

## Reusable Pipe Design

The existing `AppDriver` owns the target process. `AppDriver.Dispose` kills the
process even when `AttachTo` was used. The CLI needs a non-owning attach mode
and a target-side pipe listener that survives across short-lived CLI processes.

The reusable CLI path should work like this:

- The CLI is a new project that references the existing `WpfPilot` library.
- Each CLI invocation resolves the target process by PID, process name, or
  window title.
- The CLI derives a stable pipe name for that process, for example
  `wpfpilot-cli-v1-pid-{processId}`.
- The CLI first tries to connect to that pipe.
- If the connection succeeds, the existing injected payload is reused.
- If the connection fails, the CLI injects the payload with the stable pipe name
  and connects again.
- The CLI performs one logical operation, writes JSON to stdout, and exits.
- The CLI closes only its client pipe handle. It does not kill the target app and
  does not shut down the target-side listener.

The injected payload should keep one reusable command listener alive for the
stable pipe. When a CLI process disconnects, the payload should return to
waiting for the next connection on the same pipe instead of exiting the command
loop.

Implemented behavior:

- One active client at a time per target process.
- Sequential CLI runs reuse the same target-side listener.
- If a second CLI process connects while one command is running, the named-pipe
  client waits for the reusable listener to accept another connection. If that
  wait exceeds the bounded connect window, the CLI reports `pipe-failed`; the
  current implementation does not emit `pipe-busy` for this path.
- Once installed, the listener stays open until the target process exits.
- The listener must be cheap while idle: waiting for a pipe connection or waiting
  for the next command should not rebuild the visual tree, take screenshots, or
  subscribe to WPF events.
- Sending snapshots or events is client-controlled. The server starts producing
  outbound messages only after a connected client sends a start-sending command,
  and stops after a stop-sending command or client disconnect.

This requires changing server-side pipe handling. The current `NamedPipeServer`
and `AppDriverPayload.CommandLoop` are designed around a single connected
client. The CLI path needs a reusable server loop that accepts a connection,
processes commands, handles client disconnect, then waits for the next
connection.

The normal test path can keep using random pipe names and one-off driver-owned
sessions.

## Sending Model

Most CLI commands remain request/response: the client sends one command and the
server sends one response. The reusable listener stays open afterward, but it is
not doing inspection work.

For live inspection, a connected client can switch the pipe into a sending mode:

1. Client connects to the reusable pipe.
2. Client sends `StartSendingCommand` with a stream kind and options.
3. Server responds with a subscription ID.
4. Server sends framed messages for that subscription until stopped.
5. Client sends `StopSendingCommand`, or disconnects.
6. Server cancels the subscription and returns to idle command processing.

Sending state should be connection-scoped. If a client disconnects, all streams
created by that client are stopped automatically. The server should never keep
building trees or screenshots for a missing receiver.

Initial stream kinds:

- `visual-tree`: periodically sends a compact visual tree snapshot.
- `visual-tree-delta`: sends changed nodes when the implementation can track
  deltas; this can start as full snapshots with a `sequence` number.
- `screenshot`: periodically sends main window or target element screenshots.
- `event-log`: sends selected WPF events or command results if/when event hooks
  are implemented.

Suggested start command:

```csharp
{
    Kind = "StartSendingCommand",
    StreamKind = "visual-tree",
    IntervalMs = 1000,
    PropNames = new[] { "Name", "Text", "Content", "IsVisible", "IsEnabled" },
    MaxDepth = 5
}
```

Suggested start response:

```csharp
{
    SubscriptionId = "sub-1",
    StreamKind = "visual-tree",
    Status = "started"
}
```

Suggested stream message:

```csharp
{
    Kind = "StreamMessage",
    SubscriptionId = "sub-1",
    Sequence = 12,
    TimestampUtc = "2026-05-08T18:20:00.0000000Z",
    PayloadKind = "visual-tree",
    Payload = new[] { /* node DTOs */ }
}
```

Suggested stop command:

```csharp
{
    Kind = "StopSendingCommand",
    SubscriptionId = "sub-1"
}
```

Suggested stop response:

```csharp
{
    SubscriptionId = "sub-1",
    Status = "stopped"
}
```

The pipe framing should continue to use `MessagePacker` plus newline-delimited
messages. In sending mode, the server is allowed to write more than one message
for a single client command. That means the client side needs a streaming read
loop for stream commands, while normal request/response commands can continue
using `GetResponse`.

## Command Shape

General form:

```powershell
WpfPilot.Cli.exe <command> [target options] [command options] [output options]
```

Exactly one target selector is required for commands that inspect an app:

```text
--pid <int>
--process <name>
--window-title <text>
```

Common options:

```text
--timeout-ms <int>       Default: 10000
--format json|text       Default: json
--pretty                 Pretty-print JSON
--hide-empty             Hide null and empty JSON properties
--use-short-ids          Show GUID TargetIds as 8-character suffixes and accept those suffixes as input
--debug                  Include diagnostic details in error responses
--no-inject              Fail if the reusable target pipe is not already active
--pipe-id <name>         Optional custom pipe identity, defaults to pid-based
--allow-actions          Required by mutating commands when configured in strict mode
--allow-arbitrary-invoke Required for advanced invoke payloads
--after none|target|tree Action response snapshot preference
```

The CLI should write the primary response to stdout. Diagnostics and verbose
logs should go to stderr so agents can parse stdout safely.

`--debug` adds diagnostic lines to the JSON `diagnostics` array and mirrors
them to stderr. For expected, stable CLI errors this includes command and error
code details rather than stack traces; unexpected process-level failures may
still be reported by the host runtime.

`--use-short-ids` defaults to `true`. When enabled, GUID `targetId`, `parentId`,
`childIds`, and `rootIds` values are printed as the last 8 characters of the
GUID. Targeted commands such as `node`, `props`, `selectors`, `screenshot`,
`stream screenshot`, and action commands resolve those 8-character suffixes back
to the full target-side ID before sending a payload command. Use
`--use-short-ids false` to print and require full GUIDs.

## Build Artifact

`WpfPilot.Cli` is built by the solution and published intentionally as a
framework-dependent artifact:

```powershell
.\build.ps1 publish-cli

# Equivalent direct publish:
dotnet publish .\WpfPilot.Cli\WpfPilot.Cli.csproj --configuration Release --output .\artifacts\WpfPilot.Cli\Release\
```

The published folder contains `WpfPilot.Cli.exe`, runtime configuration,
dependencies, WpfPilot injector resources, and target-framework-specific
`WpfPilot` payload folders for .NET Framework, .NET Core 3.1, and modern .NET.
The library NuGet package remains focused on `WpfPilot`; the CLI artifact is
produced separately.

## JSON Envelope

All JSON commands should return the same envelope.

Success:

```json
{
  "ok": true,
  "command": "tree",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {},
  "diagnostics": []
}
```

Error:

```json
{
  "ok": false,
  "command": "tree",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp"
  },
  "error": {
    "code": "command-timeout",
    "message": "Timed out while reading the visual tree.",
    "details": {}
  },
  "diagnostics": []
}
```

Recommended error codes:

- `invalid-arguments`
- `target-not-found`
- `ambiguous-target`
- `unsupported-target`
- `attach-failed`
- `injection-failed`
- `pipe-failed`
- `pipe-busy`
- `command-timeout`
- `target-exited`
- `protocol-error`
- `stale-target`
- `no-match`

## Exit Codes

- `0`: command succeeded. A successful `find` with no matches still exits `0`
  unless `--require-match` is used.
- `1`: invalid arguments or usage.
- `2`: target process was not found or was ambiguous.
- `3`: target process is unsupported.
- `4`: attach or injection failed.
- `5`: pipe/protocol failure.
- `6`: command timed out.
- `7`: target process exited or crashed.
- `8`: no match when `--require-match` was requested.
- `9`: unexpected CLI error.
- `10`: reusable target pipe is busy.

## Commands

### `processes`

Lists likely WPF processes by default. This command does not inject into
anything.

Usage:

```powershell
WpfPilot.Cli.exe processes [--name <text>] [--show-all] [--pretty]
```

Use `--show-all` to include processes that are not likely WPF targets.

Expected response:

```json
{
  "ok": true,
  "command": "processes",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": null,
  "data": {
    "count": 1,
    "processes": [
      {
        "pid": 1234,
        "processName": "WpfPilot.ExampleApp",
        "mainWindowTitle": "ExampleApp",
        "architecture": "x64",
        "framework": "dotnet",
        "isWpfCandidate": true
      }
    ]
  },
  "diagnostics": []
}
```

### `ping`

Attaches, verifies that the payload can answer, returns basic target
information, then exits.

Usage:

```powershell
WpfPilot.Cli.exe ping --pid 1234
```

Expected response:

```json
{
  "ok": true,
  "command": "ping",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "payloadInjected": true,
    "rootCount": 1
  },
  "diagnostics": []
}
```

Implementation note: `ping` should use the reusable pipe handshake. If the pipe
is already active, it should not reinject. If the pipe is inactive and injection
is allowed, it injects once and starts the reusable listener.

### `pipe`

Inspects the reusable payload pipe for a target process. The normal CLI design
does not close this pipe once installed; it remains available until the target
process exits.

Usage:

```powershell
WpfPilot.Cli.exe pipe status --pid 1234
```

Expected `pipe status` response:

```json
{
  "ok": true,
  "command": "pipe status",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "pipeName": "wpfpilot-cli-v1-pid-1234",
    "isReusable": true,
    "isBusy": false,
    "isSending": false,
    "activeSubscriptions": [],
    "totalCommandsHandled": 42,
    "idleMode": "waiting-for-client-or-command"
  },
  "diagnostics": []
}
```

### `stream`

Starts a client-controlled stream and keeps the CLI process connected until the
client stops it, the duration expires, or the user cancels the process.

Usage:

```powershell
WpfPilot.Cli.exe stream visual-tree --pid 1234 --interval-ms 1000 --duration-ms 10000
WpfPilot.Cli.exe stream screenshot --pid 1234 --image-format png --interval-ms 2000
```

Options:

```text
visual-tree|visual-tree-delta|screenshot|event-log
--interval-ms <int>      Default: 1000.
--duration-ms <int>      Optional. Stop automatically after this duration.
--props <csv>            Properties for visual-tree streams.
--target-id <id>         Optional target for screenshots or scoped streams. Accepts full or short IDs.
--image-format png|jpg|jpeg|bmp|gif
```

Implemented first response:

```json
{
  "ok": true,
  "command": "stream visual-tree",
  "timestampUtc": "2026-05-08T18:20:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "subscriptionId": "sub-1",
    "streamKind": "visual-tree",
    "status": "started"
  },
  "diagnostics": []
}
```

Implemented stream message envelope:

```json
{
  "ok": true,
  "command": "stream visual-tree",
  "timestampUtc": "2026-05-08T18:20:01.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp"
  },
  "data": {
    "streamKind": "visual-tree",
    "message": {
      "subscriptionId": "sub-1",
      "kind": "visual-tree",
      "sequence": 1,
      "timestampUtc": "2026-05-08T18:20:01.0000000Z",
      "data": {
        "isDelta": false,
        "snapshot": {}
      }
    }
  },
  "diagnostics": []
}
```

When the CLI receives Ctrl+C or reaches `--duration-ms`, the handler attempts to
send `StopSendingCommand` before exiting when the pipe is still connected. If
the process is terminated abruptly, the server detects client disconnect and
cancels the subscription. Real CLI tests verify start, message, and stop
envelopes for all stream kinds, plus idle cleanup after duration-limited
streams.

### `tree`

Returns a snapshot of the visual tree.

Usage:

```powershell
WpfPilot.Cli.exe tree --pid 1234 --props Name,Text,Content,AutomationProperties.AutomationId --max-depth 5 --pretty
```

Options:

```text
--props <csv>            Property names to include. Default: compact agent set.
--props default          Use WpfPilot's default property set.
--props none             Return structure only.
--root <targetId>        Return only a subtree. Accepts full or short IDs.
--max-depth <int>        Limit tree depth after capture.
--shape flat|nested      Default: flat.
--type-names <csv>       Include only exact WPF type names, e.g. Button,TextBlock,TextBox,MenuItem.
--include-path           Include generated ancestry path strings.
--include-hidden         Do not filter hidden/collapsed nodes client-side.
```

Recommended compact agent property set:

```text
Name,Uid,Title,Text,Content,Header,AutomationProperties.Name,
AutomationProperties.AutomationId,IsVisible,IsEnabled,ActualWidth,ActualHeight
```

Expected response:

```json
{
  "ok": true,
  "command": "tree",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "rootIds": ["7d9c8b9d-7e9f-4dc7-8f1c-4f0e6f7e1000"],
    "nodeCount": 3,
    "shape": "flat",
    "properties": ["Name", "Text", "Content"],
    "nodes": [
      {
        "targetId": "7d9c8b9d-7e9f-4dc7-8f1c-4f0e6f7e1000",
        "typeName": "AppRoots",
        "parentId": null,
        "childIds": ["53e4c0c4-5c57-4b1f-b6c6-cc067e5c2000"],
        "depth": 0,
        "index": 0,
        "path": "AppRoots[0]",
        "properties": {}
      },
      {
        "targetId": "53e4c0c4-5c57-4b1f-b6c6-cc067e5c2000",
        "typeName": "MainWindow",
        "parentId": "7d9c8b9d-7e9f-4dc7-8f1c-4f0e6f7e1000",
        "childIds": ["6f0cc4c7-c9bd-45a3-9f0f-10d553a43000"],
        "depth": 1,
        "index": 0,
        "path": "AppRoots[0]/MainWindow[0]",
        "properties": {
          "Name": "",
          "Title": "ExampleApp"
        }
      },
      {
        "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
        "typeName": "Button",
        "parentId": "53e4c0c4-5c57-4b1f-b6c6-cc067e5c2000",
        "childIds": [],
        "depth": 2,
        "index": 0,
        "path": "AppRoots[0]/MainWindow[0]/Button[0]",
        "properties": {
          "Name": "HelloWorldButton",
          "Content": "Click here"
        }
      }
    ]
  },
  "diagnostics": []
}
```

### `find`

Searches a visual tree snapshot and returns matching node summaries.

Usage:

```powershell
WpfPilot.Cli.exe find --pid 1234 --type Button --prop Name=HelloWorldButton --include path,properties
```

Options:

```text
--type <name>                    Exact type name.
--type-contains <text>           Type substring match.
--name <text>                    Shortcut for --prop Name=<text>.
--automation-id <text>           Shortcut for --prop AutomationProperties.AutomationId=<text>.
--text <text>                    Match Text or Content.
--prop <name=value;...>          Semicolon-separated exact property filters.
--contains <name=value;...>      Semicolon-separated property contains filters.
--regex <name=pattern;...>       Semicolon-separated property regex filters.
--visible                        Require IsVisible=true when available.
--enabled                        Require IsEnabled=true when available.
--case-sensitive                 Default: false.
--limit <int>                    Default: 50.
--require-match                  Exit 8 when no matches are found.
--include <csv>                  path,properties,children,ancestors.
```

Expected response:

```json
{
  "ok": true,
  "command": "find",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "count": 1,
    "truncated": false,
    "matches": [
      {
        "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
        "typeName": "Button",
        "path": "AppRoots[0]/MainWindow[0]/Grid[0]/Button[0]",
        "properties": {
          "Name": "HelloWorldButton",
          "Content": "Click here",
          "IsVisible": true,
          "IsEnabled": true
        },
        "childCount": 0
      }
    ]
  },
  "diagnostics": []
}
```

### `node`

Returns details for one known `TargetId`.

Usage:

```powershell
WpfPilot.Cli.exe node --pid 1234 --target-id 6f0cc4c7-c9bd-45a3-9f0f-10d553a43000 --props default --ancestors --children
```

Options:

```text
--target-id <id>         Required. Accepts full or short IDs.
--props <csv|default>    Properties to include.
--ancestors              Include ancestor summaries.
--children               Include direct child summaries.
--subtree-depth <int>    Include a limited subtree.
```

Expected response:

```json
{
  "ok": true,
  "command": "node",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "node": {
      "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
      "typeName": "Button",
      "parentId": "53e4c0c4-5c57-4b1f-b6c6-cc067e5c2000",
      "childIds": [],
      "depth": 3,
      "path": "AppRoots[0]/MainWindow[0]/Grid[0]/Button[0]",
      "properties": {
        "Name": "HelloWorldButton",
        "Content": "Click here",
        "ActualWidth": 120.0,
        "ActualHeight": 40.0
      }
    },
    "ancestors": [
      {
        "targetId": "53e4c0c4-5c57-4b1f-b6c6-cc067e5c2000",
        "typeName": "MainWindow",
        "properties": {
          "Title": "ExampleApp"
        }
      }
    ],
    "children": []
  },
  "diagnostics": []
}
```

If the ID no longer exists:

```json
{
  "ok": false,
  "command": "node",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp"
  },
  "error": {
    "code": "stale-target",
    "message": "TargetId was not found in the current visual tree.",
    "details": {
      "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000"
    }
  },
  "diagnostics": []
}
```

### `props`

Returns selected property values for a node. The first implementation can ask
the existing visual tree command for property names the CLI already knows. Full
property discovery should use a later `DescribeTargetCommand`.

Usage:

```powershell
WpfPilot.Cli.exe props --pid 1234 --target-id 6f0cc4c7-c9bd-45a3-9f0f-10d553a43000 --props Name,Content,IsVisible
```

Options:

```text
--target-id <id>         Required. Accepts full or short IDs.
--props <csv>            Include selected property names.
```

Expected response:

```json
{
  "ok": true,
  "command": "props",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
    "typeName": "Button",
    "properties": [
      {
        "name": "Name",
        "value": "HelloWorldButton",
        "valueType": "System.String",
        "isReadOnly": false
      },
      {
        "name": "Content",
        "value": "Click here",
        "valueType": "System.String",
        "isReadOnly": false
      }
    ]
  },
  "diagnostics": []
}
```

Implementation note: the current `GetVisualTreeCommand` returns values for
property names the client asks for; it does not list every property available on
the target.

### `selectors`

Generates candidate selectors for a node. Selectors are not executed by the CLI;
they are hints an LLM agent can use when writing WpfPilot tests or follow-up
queries.

Usage:

```powershell
WpfPilot.Cli.exe selectors --pid 1234 --target-id 6f0cc4c7-c9bd-45a3-9f0f-10d553a43000
```

Expected response:

```json
{
  "ok": true,
  "command": "selectors",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
    "candidates": [
      {
        "selector": "x => x[\"Name\"] == \"HelloWorldButton\"",
        "confidence": 0.95,
        "reason": "Name is non-empty and unique in the current tree."
      },
      {
        "selector": "x => x.TypeName == \"Button\" && x[\"Content\"] == \"Click here\"",
        "confidence": 0.75,
        "reason": "Type and Content identify one current node."
      }
    ]
  },
  "diagnostics": []
}
```

### `screenshot`

Captures the main window or a specific node. This is read-only and reuses
`ScreenshotCommand`.

Usage:

```powershell
WpfPilot.Cli.exe screenshot --pid 1234 --target-id 6f0cc4c7-c9bd-45a3-9f0f-10d553a43000 --image-format png --out .\button.png
```

Options:

```text
--target-id <id>         Optional. If omitted, capture the main window. Accepts full or short IDs.
--image-format png|jpg|jpeg|bmp|gif
--out <path>             Write image bytes to this path.
--base64                 Return image bytes in JSON instead of writing a file.
```

Expected response when writing a file:

```json
{
  "ok": true,
  "command": "screenshot",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
    "format": "png",
    "path": "D:\\dev\\research\\WpfPilot\\button.png",
    "bytes": 18432
  },
  "diagnostics": []
}
```

Expected response with `--base64`:

```json
{
  "ok": true,
  "command": "screenshot",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp"
  },
  "data": {
    "targetId": null,
    "format": "png",
    "base64": "<image bytes as base64>"
  },
  "diagnostics": []
}
```

### `wait`

Polls until a matching node appears, then returns the same shape as `find`.
The command still exits; it is not a streaming watch.

Usage:

```powershell
WpfPilot.Cli.exe wait --pid 1234 --type TextBox --prop Name=EventDisplay --timeout-ms 30000
```

Options:

```text
All `find` filters
--timeout-ms <int>       Default: 30000 for wait.
--interval-ms <int>      Default: 500.
--require-visible        Alias for --visible.
```

Expected response:

```json
{
  "ok": true,
  "command": "wait",
  "timestampUtc": "2026-05-07T21:45:30.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "elapsedMs": 1240,
    "count": 1,
    "matches": [
      {
        "targetId": "c5c0ef61-159e-40d7-bccc-3b7fbdd35000",
        "typeName": "TextBox",
        "path": "AppRoots[0]/MainWindow[0]/Grid[0]/TextBox[0]",
        "properties": {
          "Name": "EventDisplay",
          "Text": "Event Displayer"
        }
      }
    ]
  },
  "diagnostics": []
}
```

Timeout response:

```json
{
  "ok": false,
  "command": "wait",
  "timestampUtc": "2026-05-07T21:45:30.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp"
  },
  "error": {
    "code": "command-timeout",
    "message": "No matching element appeared before the timeout.",
    "details": {
      "timeoutMs": 30000
    }
  },
  "diagnostics": []
}
```

## Action Targeting

Mutating commands should be available because they mirror WpfPilot test
capabilities, but the CLI should make them unmistakable:

- The command name itself should be an action, such as `click`, `type`, `key`,
  `set`, `raise`, or `invoke`.
- In normal mode, an explicit action command is enough; no prompt should block
  an LLM agent.
- In strict mode, require `--allow-actions` or an environment variable such as
  `WPFPILOT_CLI_ALLOW_ACTIONS=1`.
- Arbitrary invoke is separate from ordinary action mode and requires
  `--allow-arbitrary-invoke`.
- Every action response should include the resolved target and the operation
  that was performed.

Mutating commands should support two targeting styles:

```text
--target-id <id>         Use a full `TargetId` or, by default, its 8-character suffix.
--selector ...           Use find-style filters and resolve a current target.
```

For selector targeting, action commands can reuse the `find` filter options:

```text
--type <name>
--type-contains <text>
--name <text>
--automation-id <text>
--text <text>
--prop <name=value>
--contains <name=value>
--regex <name=pattern>
--case-sensitive
```

`type --text` is the text payload to send. For `type` selector targeting, use
`--contains Text=<text>` or `--regex Text=<pattern>` instead of selector
`--text`.

Default action resolution should require exactly one match. If multiple nodes
match, return `ambiguous-target` and include the first few candidates. Options:

```text
--first                  Use the first match when multiple nodes match.
--index <int>            Use a specific zero-based match from the result set.
--require-visible        Require IsVisible=true when available.
--require-enabled        Require IsEnabled=true when available.
```

Action responses should include the resolved target and a short description of
what was sent to the app. They should also include a post-action snapshot when
requested:

```text
--after none|target|tree Default: none
```

### `click`

Clicks, right-clicks, or double-clicks an element. This mirrors
`Element.Click`, `Element.RightClick`, and `Element.DoubleClick`.

Usage:

```powershell
WpfPilot.Cli.exe click --pid 1234 --target-id 6f0cc4c7-c9bd-45a3-9f0f-10d553a43000
WpfPilot.Cli.exe click --pid 1234 --target-id <id> --button Left --after target
```

Options:

```text
--button left|right      Mouse button to click; accepts either lower or title case. Default: left.
--double                 Raise MouseDoubleClick instead of a single click.
--after none|target|tree Default: none.
```

Expected response:

```json
{
  "ok": true,
  "command": "click",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "click",
    "button": "left",
    "double": false,
    "resolvedTarget": {
      "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
      "typeName": "Button",
      "path": "AppRoots[0]/MainWindow[0]/Grid[0]/Button[0]",
      "properties": {
        "Name": "HelloWorldButton",
        "Content": "Click here"
      }
    },
    "result": {
      "success": true
    }
  },
  "diagnostics": []
}
```

Implementation note: left/right clicks can reuse `ClickCommand`. Double-click
can reuse `RaiseEventCommand` with a known `MouseButtonEventArgs` expression.

### `focus`

Moves keyboard focus to an element. This mirrors `Element.Focus`.

Usage:

```powershell
WpfPilot.Cli.exe focus --pid 1234 --target-id <id> --after target
```

Expected response:

```json
{
  "ok": true,
  "command": "focus",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "focus",
    "resolvedTarget": {
      "targetId": "c5c0ef61-159e-40d7-bccc-3b7fbdd35000",
      "typeName": "TextBox",
      "path": "AppRoots[0]/MainWindow[0]/Grid[0]/TextBox[0]",
      "properties": {
        "Name": "TextBox1"
      }
    },
    "result": {
      "success": true
    }
  },
  "diagnostics": []
}
```

Implementation note: this can reuse `InvokeCommand` with a known
`UIElement.Focus()` expression.

### `type`

Types text into a target element or sends physical text input to the active
window.

Usage:

```powershell
WpfPilot.Cli.exe type --pid 1234 --target-id <id> --text "Hello world"
WpfPilot.Cli.exe type --pid 1234 --text "Hello foreground"
```

Options:

```text
--text <text>            Required.
--target-id <id>         Optional target to focus before typing. Accepts full or short IDs.
--clear-first            Clear the target first when a target or selector is used.
--after none|target|tree Default: none.
```

When no `--target-id` or selector filter is provided, `type` sends physical
keyboard text to the currently focused element in the target process. In that
mode the command does not include a `TargetId` in the payload and `--clear-first`
has no target to clear.

Expected response:

```json
{
  "ok": true,
  "command": "type",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "type",
    "mode": "element",
    "textLength": 11,
    "resolvedTarget": {
      "targetId": "c5c0ef61-159e-40d7-bccc-3b7fbdd35000",
      "typeName": "TextBox",
      "properties": {
        "Name": "TextBox1"
      }
    },
    "result": {
      "success": true
    },
    "after": {
      "properties": {
        "Text": "Hello world"
      }
    }
  },
  "diagnostics": []
}
```

Implementation note: element mode can reuse the current `Element.Type`
behavior. Physical mode uses the same Win32 `SendInput` approach as
`Keyboard.Type` and may need to bring the target main window to the foreground
first.

### `key`

Sends physical key presses. This mirrors `Keyboard.Press`.

Usage:

```powershell
WpfPilot.Cli.exe key --pid 1234 --keys LeftCtrl+A
WpfPilot.Cli.exe key --pid 1234 --keys Tab,Enter
```

Options:

```text
--keys <sequence>        Required. Commas separate sequential presses. Plus signs hold modifiers.
--foreground             Bring the target main window to foreground first. Default: true.
--delay-ms <int>         Delay between sequential key groups. Default: 50.
```

Expected response:

```json
{
  "ok": true,
  "command": "key",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "key",
    "keys": ["LeftCtrl+A"],
    "foreground": true,
    "result": {
      "success": true
    }
  },
  "diagnostics": []
}
```

Physical key input is not sent through the named pipe today. It is generated by
the CLI process using Win32 `SendInput`, so the command should make foreground
state explicit in its response.

### `set`

Sets a CLR property on an element. This mirrors `Element.SetProperty`.

Usage:

```powershell
WpfPilot.Cli.exe set --pid 1234 --target-id <id> --property Text --value "New value" --after target
```

Options:

```text
--property <name>        Required.
--value <text>           String value.
--value <text>           String value to assign.
--after none|target|tree Default: target.
```

Expected response:

```json
{
  "ok": true,
  "command": "set",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "set",
    "property": "Text",
    "valueKind": "string",
    "resolvedTarget": {
      "targetId": "c5c0ef61-159e-40d7-bccc-3b7fbdd35000",
      "typeName": "TextBox",
      "properties": {
        "Name": "TextBox1"
      }
    },
    "result": {
      "success": true
    },
    "after": {
      "properties": {
        "Text": "New value"
      }
    }
  },
  "diagnostics": []
}
```

Implementation note: this reuses `SetPropertyCommand`. The payload already
converts strings to common WPF property types such as enums, brushes,
`Thickness`, and font values.

### `raise`

Raises a known routed event on an element. This mirrors `Element.RaiseEvent`,
but should expose a constrained event catalog rather than accepting arbitrary
expression JSON from the command line.

Usage:

```powershell
WpfPilot.Cli.exe raise --pid 1234 --target-id <id> --event Click
WpfPilot.Cli.exe raise --pid 1234 --target-id <id> --event MouseDoubleClick
```

Expected response:

```json
{
  "ok": true,
  "command": "raise",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "raise",
    "event": "Click",
    "resolvedTarget": {
      "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
      "typeName": "Button"
    },
    "result": {
      "success": true
    }
  },
  "diagnostics": []
}
```

### `invoke`

Invokes a predeclared operation against an element. This is the riskiest action
surface because WpfPilot tests can invoke arbitrary code. The CLI design should
make arbitrary code invocation an advanced opt-in feature.

Recommended safe form:

```powershell
WpfPilot.Cli.exe invoke --pid 1234 --target-id <id> --operation BringIntoView
WpfPilot.Cli.exe invoke --pid 1234 --target-id <id> --operation Focus
```

Advanced form:

```powershell
WpfPilot.Cli.exe invoke --pid 1234 --target-id <id> --code '{"Type":"p:Eval","ExpressionJson":"<expression-json>"}' --allow-arbitrary-invoke
```

`--code` is parsed as a JSON object payload before it is sent to the target. The
current supported shape is the serialized WpfPilot Eval payload with `Type` set
to `p:Eval` and `ExpressionJson` containing the expression serializer output.

Expected response:

```json
{
  "ok": true,
  "command": "invoke",
  "timestampUtc": "2026-05-07T21:45:00.0000000Z",
  "target": {
    "pid": 1234,
    "processName": "WpfPilot.ExampleApp",
    "mainWindowTitle": "ExampleApp",
    "architecture": "x64",
    "framework": "dotnet"
  },
  "data": {
    "action": "invoke",
    "operation": "BringIntoView",
    "resolvedTarget": {
      "targetId": "6f0cc4c7-c9bd-45a3-9f0f-10d553a43000",
      "typeName": "TextBlock"
    },
    "result": {
      "success": true,
      "returnValue": null
    }
  },
  "diagnostics": []
}
```

The safe operation catalog can cover common test helpers such as
`BringIntoView`, `Focus`, `Select`, `Expand`, `Collapse`, `Check`, `Uncheck`,
and control-specific conveniences. Arbitrary invoke should require an explicit
flag and should never be enabled by default in agent-facing workflows.

## Text Output

JSON should be the default. `--format text` is for humans:

```text
tree flat returned=2 total=3
- Window targetId=root Name="Main"
  - Button targetId=save Content="Save" IsEnabled=true IsVisible=true
ERROR find no-match: No matching node was found.
```

The `tree` command has a dedicated text renderer. Other successful commands
currently use a compact status line. Diagnostics, when present, are still
written to stderr. Agents should prefer JSON.

## Protocol Usage

The CLI should reuse existing command handlers wherever possible:

- `GetVisualTreeCommand`: `tree`, `find`, `node`, `selectors`, `wait`.
- `ScreenshotCommand`: `screenshot`.
- `ClickCommand`: `click --button left|right`.
- `KnownRoutedEventCommand`: `raise`.
- `SetPropertyCommand`: `set`.
- `InvokeCommand`: `focus`, selected `invoke` operations, and some element-mode
  `type` implementations.
- Client-side `Keyboard`: `key` and physical-mode `type`.

The reusable pipe path should add a small session protocol:

- `HelloCommand`: verifies protocol compatibility and returns payload metadata.
- `PingCommand`: verifies the payload can inspect the app roots.
- `PipeStatusCommand`: returns listener state such as pipe name, active command,
  active subscriptions, sending state, and total commands handled.
- `StartSendingCommand`: starts a connection-scoped stream of visual tree,
  screenshot, or event messages.
- `StopSendingCommand`: stops a connection-scoped stream.

Optional later payload commands can make the CLI safer and cleaner:

- `DescribeTargetCommand`: lists available property names and selected values.
- `TypeTextCommand`: focused replacement for expression-based `Element.Type`.
- `FocusCommand`: focused replacement for `Invoke(UIElement.Focus)`.
- `KnownRoutedEventCommand`: raises a routed event from an allow-list.
- `KnownOperationCommand`: invokes operations from an allow-list such as
  `BringIntoView`, `Select`, `Expand`, `Collapse`, `Check`, and `Uncheck`.

Suggested `HelloCommand` response at the pipe protocol level:

```csharp
{
    ProtocolVersion = 1,
    PayloadVersion = "3.0.2",
    PipeName = "wpfpilot-cli-v1-pid-1234",
    IsReusable = true
}
```

Suggested `PipeStatusCommand` response at the pipe protocol level:

```csharp
{
    PipeName = "wpfpilot-cli-v1-pid-1234",
    IsReusable = true,
    IsBusy = false,
    IsSending = false,
    ActiveSubscriptions = Array.Empty<string>(),
    TotalCommandsHandled = 42,
    IdleMode = "waiting-for-client-or-command"
}
```

Suggested `StartSendingCommand` response at the pipe protocol level:

```csharp
{
    SubscriptionId = "sub-1",
    StreamKind = "visual-tree",
    Started = true
}
```

Suggested `StopSendingCommand` response at the pipe protocol level:

```csharp
{
    SubscriptionId = "sub-1",
    Stopped = true
}
```

The CLI should wrap these lower-level payload responses in the standard CLI JSON
envelope before writing stdout.

## Server Changes

The reusable CLI pipe should be implemented without disrupting the existing test
pipe path.

Recommended changes:

- Keep `NamedPipeServer` working for the existing one-off test path.
- Add a reusable server abstraction, such as `ReusableNamedPipeServer`, or extend
  `NamedPipeServer` with an explicit reusable mode.
- The reusable server should use a deterministic pipe name and repeatedly accept
  sequential clients.
- After a client disconnects, the server should disconnect or recreate its
  `NamedPipeServerStream` and then return to waiting for the next connection.
- If `ReadLine` returns null before a command is read, treat it as a clean client
  disconnect rather than a protocol error.
- Keep one command in flight at a time. This matches the current command-loop
  lock and the WPF dispatcher model.
- Keep the reusable listener installed until the target process exits. Do not
  close it as part of normal CLI cleanup.
- Add subscription cancellation so `StopSendingCommand` and client disconnects
  stop any active stream work immediately.
- In sending mode, run stream production on a cancellable background task and
  keep reading client commands so `StopSendingCommand` can be received.
- Serialize writes to the pipe. A command response and a stream message should
  never write at the same time.
- Ensure the idle listener does no visual tree construction, screenshot capture,
  WPF event subscription, or polling until a command or stream subscription asks
  for it.
- Guard duplicate injections. If `StartAppDriver` is called again with the same
  reusable pipe name, it should not start a second listener for that pipe.

Suggested target-side registry:

```csharp
private static readonly ConcurrentDictionary<string, ReusablePipeSession> Sessions = new();
```

`StartAppDriver` can parse an option from its argument string, such as:

```text
pipeName?dllPath?mode=ReusableCli
```

For the normal test path, it starts the existing command loop. For the CLI path,
it starts or reuses a `ReusablePipeSession`.

## Implementation Notes

- Build a new project such as `WpfPilot.Cli` that references `WpfPilot`.
- Prefer `System.CommandLine` or a similarly explicit parser so command help is
  predictable for agents.
- Factor target resolution into a reusable service:
  `TargetResolver.Resolve(pid|process|windowTitle)`.
- Factor attach and pipe reuse into a new session type, such as
  `CliAppSession`, `ReusableAppSession`, or `AppConnection`.
- `CliAppSession` should use deterministic CLI pipe names, try connect first,
  inject only when needed, and never kill the target process during cleanup.
- Reuse existing `GetVisualTreeCommand` for tree capture. Add a public or
  internal helper that returns node DTOs directly so the CLI does not need to
  reflect over `Element.TargetId`.
- For `props`, return values for requested or known property names initially.
  Full property discovery should use `DescribeTargetCommand`.
- Keep stdout clean. Do not write logs, progress, or stack traces to stdout.
- Normalize all property values to simple JSON scalars when possible. Use
  strings for values that come from WPF-specific types the agent environment may
  not load.
- Include `TargetId` in every node summary, but encourage selectors generated
  from `Name`, automation properties, text, type, and path because `TargetId`
  can go stale when controls are recreated.
- Limit output by default. Large WPF visual trees can overwhelm an LLM context.
  `tree` should have sensible `--max-depth`, `--limit`, or `--props` guidance in
  help text.
- Treat `find` with zero matches as a successful empty result unless
  `--require-match` is present.
- Gate high-risk actions. Clicks, key presses, typing, and property sets should
  be explicit commands. Arbitrary invoke should require an extra flag such as
  `--allow-arbitrary-invoke`.
- Never call `Process.Kill` from CLI cleanup.

## AppDriver Shape

Subclassing `AppDriver` is not a good fit in the current code:

- `AppDriver` is `sealed`.
- Its constructor is private.
- Key fields such as `Channel`, `PropNames`, and the element cache are private.
- `Dispose` always kills the target process when it is still running.

We could change those constraints, but subclassing would still couple the CLI to
test-runner ownership rules. A cleaner approach is composition plus a small
shared connection layer.

Recommended shape:

```csharp
internal sealed class AppConnection : IDisposable
{
    public WpfProcess Process { get; }
    public NamedPipeClient Channel { get; }
    public bool OwnsProcess { get; }
    public bool ReusesPipe { get; }
}
```

`AppDriver` would keep its current public API and wrap an `AppConnection` with
`OwnsProcess = true` for `Launch` and the current behavior for tests.

The CLI would use a separate wrapper:

```csharp
internal sealed class CliAppSession : IDisposable
{
    public static CliAppSession AttachReusable(TargetSelector target);
    public IReadOnlyList<NodeDto> GetTree(...);
    public CommandResult Send(...);
}
```

`CliAppSession` uses `AppConnection` with `OwnsProcess = false` and
`ReusesPipe = true`. Its `Dispose` closes the client pipe only.

If we want a public reusable driver later, prefer a factory over subclassing:

```csharp
public static AppDriver AttachToReusable(int processId);
public static AppDriver AttachTo(int processId, AppDriverOptions options);
```

Where:

```csharp
public sealed class AppDriverOptions
{
    public bool OwnProcess { get; init; } = true;
    public bool ReusePipe { get; init; }
    public string? PipeName { get; init; }
}
```

The important design point is to separate three concerns that are currently
bundled inside `AppDriver`: process ownership, pipe naming/reuse, and the
high-level element API.

## Example Agent Workflow

1. Find the target:

   ```powershell
   WpfPilot.Cli.exe processes --pretty
   ```

2. Check that the reusable payload pipe is available. This injects only if the
   reusable pipe is not already active:

   ```powershell
   WpfPilot.Cli.exe ping --pid 1234 --pretty
   ```

3. Get a compact tree:

   ```powershell
   WpfPilot.Cli.exe tree --pid 1234 --max-depth 4 --pretty
   ```

4. Find likely controls:

   ```powershell
   WpfPilot.Cli.exe find --pid 1234 --type Button --contains Content=Open --include path,properties --pretty
   ```

5. Inspect one node:

   ```powershell
   WpfPilot.Cli.exe node --pid 1234 --target-id <id> --ancestors --children --pretty
   ```

6. Interact when explicitly requested:

   ```powershell
   WpfPilot.Cli.exe click --pid 1234 --target-id <id> --after target --pretty
   WpfPilot.Cli.exe type --pid 1234 --target-id <id> --text "hello" --pretty
   WpfPilot.Cli.exe key --pid 1234 --keys Tab,Enter --pretty
   ```

7. Generate test selector hints:

   ```powershell
   WpfPilot.Cli.exe selectors --pid 1234 --target-id <id> --pretty
   ```
