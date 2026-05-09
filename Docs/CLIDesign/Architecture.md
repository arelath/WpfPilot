# CLI Architecture

This document describes the implemented architecture for `WpfPilot.Cli`, the
command line application that lets an LLM agent inspect and interact with a
running WPF application through WpfPilot.

The CLI is built around a reusable target-side pipe. Once the payload is
installed in the WPF process, the pipe listener remains available. The listener
does not do expensive work while idle; visual tree snapshots, screenshots, and
event streams start only when a connected client asks for them.

## High-Level Shape

```text
LLM agent / shell
  -> WpfPilot.Cli.exe
  -> CliAppSession
  -> reusable named pipe: wpfpilot-cli-v1-pid-{pid}
  -> AppDriverPayload reusable listener inside target WPF app
  -> WPF dispatcher / visual tree / command handlers
```

The CLI process is short-lived for normal commands. It connects to the reusable
pipe, sends one command, receives a JSON response, and exits. The target
application and reusable pipe listener continue running.

For explicit streaming commands, the CLI process remains connected until the
stream is stopped, the requested duration expires, or the client disconnects.

## Projects

### `WpfPilot.Cli`

Executable project. Responsibilities:

- Parse command line arguments.
- Resolve the target process.
- Attach to or install the reusable WpfPilot payload pipe.
- Dispatch command implementations.
- Convert WpfPilot payload responses into stable CLI JSON envelopes.
- Keep stdout machine-readable and send diagnostics to stderr.

### `WpfPilot`

Existing library with targeted changes:

- Add reusable pipe support.
- Add a non-owning reusable attach/session path.
- Expose enough visual tree data for the CLI without reflection.
- Add small session commands for pipe handshake, status, and start/stop sending.
- Preserve the existing test-facing `AppDriver` behavior by default.

## CLI Application Classes

### `Program`

Entrypoint for `WpfPilot.Cli.exe`.

Responsibilities:

- Build the command tree.
- Configure JSON/text output mode.
- Route parsed commands to command handlers.
- Map exceptions to CLI error envelopes and exit codes.

Implemented parser: `System.CommandLine`, which provides predictable command
help and typed parsing.

### `CliRootCommand`

Builds the command hierarchy:

- `processes`
- `ping`
- `pipe status`
- `tree`
- `find`
- `node`
- `props`
- `selectors`
- `screenshot`
- `wait`
- `stream`
- `click`
- `focus`
- `type`
- `key`
- `set`
- `raise`
- `invoke`

This class should only define command shape and bind options. It should not
contain WPF or pipe logic.

### `TargetSelector`

Value object describing how the user selected the target:

```csharp
internal sealed record TargetSelector(
    int? ProcessId,
    string? ProcessName,
    string? WindowTitle,
    string? PipeId);
```

Exactly one of `ProcessId`, `ProcessName`, or `WindowTitle` should be set for
commands that attach to an app.

### `TargetResolver`

Finds and validates the target process.

Responsibilities:

- Resolve by PID, process name, or main window title.
- For process-name targets, check the executable-adjacent
  `WpfPilot.Cli.ProcessCache.json` first and try the cached PID before doing a
  full process scan.
- Detect ambiguous process-name/window-title matches.
- Return process metadata used in every CLI response.
- List likely WPF processes by default, with `processes --show-all` available
  for unfiltered process listings.

Implemented output DTO:

```csharp
public sealed record TargetInfo(
    int Pid,
    string ProcessName,
    string? MainWindowTitle,
    string Architecture,
    string Framework,
    bool IsWpfCandidate);
```

### `CliPipeName`

Centralizes deterministic pipe naming.

```csharp
internal static class CliPipeName
{
    public static string ForProcess(int processId, string? pipeId = null);
}
```

Default name:

```text
wpfpilot-cli-v1-pid-{processId}
```

`pipeId` allows multiple independent sessions only when the caller explicitly
asks for that.

### `CliAppSession`

Main reusable connection abstraction used by command handlers.

Responsibilities:

- Try connecting to the deterministic reusable pipe.
- If unavailable, inject the payload in reusable CLI mode.
- Perform the `HelloCommand` handshake.
- Send request/response commands.
- Open streaming reads for `stream` commands.
- Dispose only the CLI-side pipe connection.

Important: this class never owns the target process and never kills it.

Implemented shape:

```csharp
public sealed class CliAppSession : ICliStreamingAppSession
{
    public TargetInfo Target { get; }
    public string PipeName { get; }

    public static CliAppSession Attach(TargetSelector selector, CliAttachOptions options);
    public dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs);
    public ICliStreamConnection StartStream(IReadOnlyDictionary<string, object> command, int timeoutMs);
}
```

### `CliAttachOptions`

Options that affect connection and injection.

```csharp
public sealed class CliAttachOptions
{
    public bool AllowInject { get; }
    public int TimeoutMs { get; }
    public string? PipeId { get; }
}
```

### `CommandHandler` Classes

Each CLI command should have a small handler class. Examples:

- `ProcessesCommandHandler`
- `PingCommandHandler`
- `TreeCommandHandler`
- `FindCommandHandler`
- `NodeCommandHandler`
- `PropsCommandHandler`
- `ScreenshotCommandHandler`
- `StreamCommandHandler`
- `ClickCommandHandler`
- `TypeCommandHandler`
- `KeyCommandHandler`
- `SetCommandHandler`

Handlers should:

- Resolve or attach to the target.
- Build one payload command or local action.
- Convert results to CLI DTOs.
- Avoid direct console writes except through `CliOutput`.

### `ElementSelector`

Represents target element selection for action commands.

Supported selectors:

- `--target-id`
- `--type`
- `--name`
- `--automation-id`
- `--text`
- `--prop`
- `--contains`
- `--regex`

### `ElementResolver`

Resolves an `ElementSelector` to exactly one node for action commands.

Responsibilities:

- Fetch a current tree snapshot.
- Apply selector filters.
- Enforce exactly one match by default.
- Support `--first` and `--index`.
- Return `ambiguous-target`, `stale-target`, or `no-match` errors as needed.

### `TreeSnapshotService`

Transforms raw WpfPilot visual tree nodes into CLI-friendly DTOs.

Responsibilities:

- Request the tree with selected property names.
- Compute depth, index, root IDs, and path strings.
- Produce flat or nested response shapes.
- Apply max-depth and output limits.
- Normalize property values to JSON scalars.

### `SelectorSuggestionService`

Generates stable selector hints for a node.

Signals to prefer:

- `AutomationProperties.AutomationId`
- `AutomationProperties.Name`
- `Name`
- `Uid`
- Type plus text/content/header
- Structural path only as a weaker fallback

### `CliResponseFactory`

Builds the standard JSON envelope:

```json
{
  "ok": true,
  "command": "tree",
  "target": {},
  "data": {},
  "diagnostics": []
}
```

### `CliOutput`

Owns stdout/stderr behavior.

Responsibilities:

- Write JSON or human text output.
- Keep stdout clean for agent parsing.
- Send logs, warnings, and debug traces to stderr.

### `ExitCodeMapper`

Maps known errors to stable process exit codes.

Examples:

- `0`: success.
- `1`: invalid arguments.
- `2`: target not found or ambiguous.
- `4`: attach/injection failed.
- `5`: pipe/protocol failure.
- `6`: command timeout.
- `8`: no match when `--require-match` is used.
- `10`: reusable target pipe is busy.

## WpfPilot Changes

### Add Reusable Pipe Mode

Current behavior:

- `AppDriver` creates a random pipe name per driver.
- `AppDriverPayload.CommandLoop` creates one `NamedPipeServer`.
- The server expects a single command loop tied to that connection.

Implemented reusable CLI behavior:

- CLI derives a deterministic pipe name per target process.
- Payload keeps the reusable listener open after client disconnects.
- The listener is idle and cheap until a command arrives.
- Duplicate injection with the same pipe name reuses the existing listener.

Implemented pieces:

- Keep existing one-off `NamedPipeServer` path for tests.
- `ReusableNamedPipeServer` accepts sequential clients for the reusable path.
- `ReusablePipeSession` tracks listener state, counters, and active streams.
- `ReusablePipeSessionRegistry` keeps one session per pipe name:

```csharp
private static readonly ConcurrentDictionary<string, ReusablePipeSession> Sessions = new();
```

The reusable server accepts one active client connection. A second CLI process
waits in the named-pipe connect path until the listener is available; if that
wait exceeds the bounded connect window, the CLI reports `pipe-failed`. The
current implementation does not surface a separate `pipe-busy` result for this
case.

### Extend Injection Arguments

Current payload args are shaped like:

```text
pipeName?dllPath
```

Add an optional mode segment:

```text
pipeName?dllPath?mode=ReusableCli
```

If no mode is provided, preserve current behavior.

### Add Session Protocol Commands

Add lightweight command handlers:

- `HelloCommand`
- `PingCommand`
- `PipeStatusCommand`
- `StartSendingCommand`
- `StopSendingCommand`

`HelloCommand` verifies protocol compatibility and tells the CLI whether it is
connected to a reusable listener.

`PipeStatusCommand` reports:

- pipe name
- busy state
- sending state
- active subscriptions
- total commands handled
- idle mode

`StartSendingCommand` and `StopSendingCommand` control server-side outbound
messages.

### Keep Server Idle Until Asked

The reusable listener should not do ongoing visual tree work on its own.

Allowed idle work:

- Wait for a client connection.
- Wait for the next packed command.
- Maintain tiny session metadata.

Disallowed idle work:

- Rebuilding the visual tree.
- Polling the WPF dispatcher.
- Taking screenshots.
- Subscribing to WPF events.
- Sending messages to a missing client.

### Add Client-Controlled Sending

Streaming should be explicit and connection-scoped.

Implementation requirements:

- `StartSendingCommand` creates a subscription and returns `SubscriptionId`.
- Stream work runs on a cancellable background task.
- Stream messages use the existing packed newline framing.
- Writes to the pipe are serialized through one writer lock.
- `StopSendingCommand` cancels a subscription.
- Client disconnect cancels all subscriptions owned by that connection.

Initial stream kinds:

- `visual-tree`
- `visual-tree-delta`
- `screenshot`
- `event-log`

### Split Connection Ownership From AppDriver

Current `AppDriver` concerns are bundled together:

- process ownership
- injection
- pipe naming
- pipe client
- element cache
- high-level API

For CLI support, extract connection/session behavior behind a small abstraction.

Recommended internal class:

```csharp
internal sealed class AppConnection : IDisposable
{
    public WpfProcess Process { get; }
    public NamedPipeClient Channel { get; }
    public bool OwnsProcess { get; }
    public bool ReusesPipe { get; }
}
```

`AppDriver` can keep the existing public behavior. The CLI can use a
non-owning reusable connection.

### Avoid Subclassing AppDriver

Subclassing `AppDriver` is not recommended:

- `AppDriver` is currently `sealed`.
- Its constructor is private.
- Important state is private.
- `Dispose` currently kills the target process.

Prefer composition:

- `AppDriver` remains the test API.
- `CliAppSession` owns CLI behavior.
- Shared connection code lives below both.

If a public API is desired later, prefer options/factories:

```csharp
public static AppDriver AttachToReusable(int processId);
public static AppDriver AttachTo(int processId, AppDriverOptions options);
```

### Expose Visual Tree DTOs

The CLI needs IDs, parent/child links, type names, paths, and property values.
Today that data is mostly internal to `AppDriver` and `Element`.

Add an internal or public DTO-returning helper so the CLI does not need
reflection:

```csharp
internal sealed record VisualTreeNodeDto(
    string TargetId,
    string TypeName,
    string? ParentId,
    IReadOnlyList<string> ChildIds,
    IReadOnlyDictionary<string, object?> Properties);
```

Possible API:

```csharp
internal IReadOnlyList<VisualTreeNodeDto> GetVisualTreeSnapshot(HashSet<string> propNames, int timeoutMs);
```

### Preserve Existing Test Behavior

The existing test API should continue to work:

- `AppDriver.Launch` still owns and kills the launched process on dispose.
- `AppDriver.AttachTo` can keep its current behavior unless a new options-based
  overload is introduced.
- Random pipe names remain the default for tests.
- Existing command handlers continue to support existing `Element` methods.

## Command Flow Examples

### One-Shot Tree Command

```text
WpfPilot.Cli tree --pid 1234
  -> TargetResolver resolves process
  -> CliAppSession tries wpfpilot-cli-v1-pid-1234
  -> if missing, inject ReusableCli payload
  -> HelloCommand handshake
  -> GetVisualTreeCommand
  -> TreeSnapshotService builds DTO response
  -> JSON to stdout
  -> CLI exits, server listener remains installed and idle
```

### Stream Command

```text
WpfPilot.Cli stream visual-tree --pid 1234
  -> connect to reusable pipe
  -> StartSendingCommand
  -> receive subscription id
  -> read StreamMessage frames until stopped
  -> StopSendingCommand on Ctrl+C or duration timeout
  -> CLI exits, server listener remains installed and idle
```

Current verification proves start envelopes, real message envelopes, final stop
envelopes, handler-level duration/cancellation stop calls, disconnect cleanup,
idle status after duration-limited real streams, and serialized writes. Real CLI
payload assertions cover `visual-tree`, `visual-tree-delta`, `screenshot`, and
`event-log`.

### Click Command

```text
WpfPilot.Cli click --pid 1234 --name Submit
  -> connect to reusable pipe
  -> fetch current tree
  -> ElementResolver resolves one node
  -> ClickCommand with TargetId
  -> JSON result
  -> CLI exits, server listener remains installed and idle
```

## Implementation Order

1. Add reusable pipe server/session infrastructure in `WpfPilot`.
2. Add `HelloCommand`, `PingCommand`, and `PipeStatusCommand`.
3. Add `CliAppSession` and target resolution in `WpfPilot.Cli`.
4. Implement `processes`, `ping`, `tree`, `find`, and `node`.
5. Add action commands that reuse existing command handlers.
6. Add `StartSendingCommand` and `StopSendingCommand`.
7. Implement `stream visual-tree` and `stream screenshot`.
8. Add optional safer payload commands such as `DescribeTargetCommand` and
   `KnownOperationCommand`.
