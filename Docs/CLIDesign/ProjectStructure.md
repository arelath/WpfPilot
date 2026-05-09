# CLI Project Structure

This document lists the implemented CLI files and the WpfPilot files changed to
support reusable CLI attach, streaming, actions, and packaging.

## New CLI Project Files

### `WpfPilot.Cli/WpfPilot.Cli.csproj`

Executable project for `WpfPilot.Cli.exe`. References `WpfPilot` and any CLI
parsing package such as `System.CommandLine`.

### `WpfPilot.Cli/Program.cs`

CLI entrypoint. Builds the root command, invokes parsing, writes final output,
and returns the mapped process exit code.

### `WpfPilot.Cli/Commands/CliRootCommand.cs`

Defines the command hierarchy and shared options. This file wires command-line
syntax to handlers but does not contain WPF or pipe logic.

### `WpfPilot.Cli/Commands/ActionCommandSupport.cs`

Shared helper for action commands. Fetches current snapshots, resolves
selector-based targets, and creates optional `--after target|tree` snapshots.

### `WpfPilot.Cli/Commands/ICommandHandler.cs`

Small interface for command handlers. Keeps command dispatch consistent.

### `WpfPilot.Cli/Commands/ProcessesCommandHandler.cs`

Implements `processes`. Lists candidate target processes without injecting into
them.

### `WpfPilot.Cli/Commands/PingCommandHandler.cs`

Implements `ping`. Connects to the reusable pipe, runs the handshake/health
check, and returns target metadata.

### `WpfPilot.Cli/Commands/PipeStatusCommandHandler.cs`

Implements `pipe status`. Returns reusable listener state such as busy state,
sending state, subscriptions, and total command count.

### `WpfPilot.Cli/Commands/TreeCommandHandler.cs`

Implements `tree`. Requests a visual tree snapshot and formats it as flat or
nested CLI JSON.

### `WpfPilot.Cli/Commands/FindCommandHandler.cs`

Implements `find`. Searches a tree snapshot using type, name, automation ID,
text, property, contains, and regex filters.

### `WpfPilot.Cli/Commands/NodeCommandHandler.cs`

Implements `node`. Returns one target node by `TargetId` with optional
ancestors, children, and subtree.

### `WpfPilot.Cli/Commands/PropsCommandHandler.cs`

Implements `props`. Returns selected property values for one node.

### `WpfPilot.Cli/Commands/SelectorsCommandHandler.cs`

Implements `selectors`. Produces confidence-scored selector suggestions for a
node.

### `WpfPilot.Cli/Commands/ScreenshotCommandHandler.cs`

Implements `screenshot`. Captures the main window or a target element and writes
the image to disk or returns base64 JSON.

### `WpfPilot.Cli/Commands/WaitCommandHandler.cs`

Implements `wait`. Polls snapshots until a selector matches or a timeout
expires.

### `WpfPilot.Cli/Commands/StreamCommandHandler.cs`

Implements `stream`. Sends `StartSendingCommand`, reads stream messages, and
sends `StopSendingCommand` during graceful cancellation.

### `WpfPilot.Cli/Commands/ClickCommandHandler.cs`

Implements `click`. Resolves a target element and sends click, right-click, or
double-click behavior through WpfPilot.

### `WpfPilot.Cli/Commands/FocusCommandHandler.cs`

Implements `focus`. Resolves a target element and moves keyboard focus to it.

### `WpfPilot.Cli/Commands/TypeCommandHandler.cs`

Implements `type`. Supports element text input and physical typing.

### `WpfPilot.Cli/Commands/KeyCommandHandler.cs`

Implements `key`. Sends physical key presses to the target application.

### `WpfPilot.Cli/Commands/SetCommandHandler.cs`

Implements `set`. Sets a target property from a string or JSON scalar value.

### `WpfPilot.Cli/Commands/RaiseCommandHandler.cs`

Implements `raise`. Raises allow-listed routed events on a target.

### `WpfPilot.Cli/Commands/InvokeCommandHandler.cs`

Implements `invoke`. Runs allow-listed safe operations and, behind an explicit
flag, advanced expression-based invoke.

### `WpfPilot.Cli/Connection/CliAppSession.cs`

Main CLI connection abstraction. Resolves the target, tries the deterministic
pipe first, injects only if needed, performs `HelloCommand`, sends commands, and
opens stream reads. Disposal closes only the CLI-side connection.

### `WpfPilot.Cli/Connection/CliAttachOptions.cs`

Connection options such as timeout, custom pipe ID, and whether injection is
allowed.

### `WpfPilot.Cli/Connection/CliPipeName.cs`

Builds deterministic reusable pipe names such as
`wpfpilot-cli-v1-pid-{processId}`.

### `WpfPilot.Cli/Targeting/TargetSelector.cs`

Value object for `--pid`, `--process`, `--window-title`, and `--pipe-id`.

### `WpfPilot.Cli/Targeting/TargetInfo.cs`

Response DTO for target metadata: PID, process name, main window title,
architecture, and framework.

### `WpfPilot.Cli/Targeting/TargetResolver.cs`

Resolves and validates target processes. Detects ambiguous or missing targets.
PID resolution uses a direct process lookup so common `--pid` commands do not
scan every process module before attaching. Process-name resolution checks the
best-effort process-name cache before falling back to a full process scan.

### `WpfPilot.Cli/Targeting/FileProcessNameCache.cs`

Stores the last PID resolved for each process name in
`WpfPilot.Cli.ProcessCache.json` next to the CLI executable. Cache failures are
ignored so target resolution can fall back to the live process scan.

### `WpfPilot.Cli/Targeting/IProcessSnapshotSource.cs`

Abstraction for live and test process snapshots, including direct PID lookup and
full process enumeration.

### `WpfPilot.Cli/Targeting/LiveProcessSnapshotSource.cs`

Live implementation of process metadata discovery for `processes` and target
resolution.

### `WpfPilot.Cli/Targeting/ElementSelector.cs`

Value object for element selection options such as target ID, type, name,
automation ID, text, property filters, and regex filters.

### `WpfPilot.Cli/Targeting/ElementResolver.cs`

Resolves an `ElementSelector` to exactly one visual tree node for action
commands.

### `WpfPilot.Cli/Services/TreeSnapshotService.cs`

Converts raw WpfPilot tree data into CLI node DTOs with depth, index, path,
root IDs, and normalized properties.

### `WpfPilot.Cli/Services/SelectorSuggestionService.cs`

Generates selector suggestions and confidence scores for one node.

### `WpfPilot.Cli/Services/ScreenshotFileService.cs`

Writes screenshot bytes to disk, normalizes output paths, and returns metadata.

### `WpfPilot.Cli/Services/ActionCommandResult.cs`

DTO shared by action responses. Carries the action name, resolved target,
payload result, requested `--after` mode, and optional post-action snapshot.

### `WpfPilot.Cli/Services/ActionGate.cs`

Implements strict action gating and arbitrary-invoke gating.

### `WpfPilot.Cli/Output/CliResponseEnvelope.cs`

DTO for the standard JSON envelope.

### `WpfPilot.Cli/Output/CliError.cs`

DTO for structured error codes, messages, and details.

### `WpfPilot.Cli/Output/CliResponseFactory.cs`

Builds success and error envelopes with target metadata, data, and diagnostics.

### `WpfPilot.Cli/Output/CliOutput.cs`

Writes JSON or text output to stdout and diagnostics to stderr.

### `WpfPilot.Cli/Output/ExitCodeMapper.cs`

Maps known errors to stable process exit codes.

### `WpfPilot.Cli/Protocol/StreamEnvelope.cs`

DTO for stream messages received from the target payload.

### `WpfPilot.Cli/Protocol/StartSendingRequest.cs`

DTO used by `stream` command handlers to start server-side sending.

### `WpfPilot.Cli/Protocol/StopSendingRequest.cs`

DTO used by stream handlers to stop server-side sending.

### `WpfPilot.Cli/Utilities/Cancellation.cs`

Central helper for Ctrl+C cancellation and graceful stream shutdown.

## New WpfPilot Library Files

### `WpfPilot/Interop/AppConnection.cs`

Shared internal abstraction for process, pipe, ownership, and reusable pipe
state. Used below `AppDriver` and by CLI session code.

### `WpfPilot/Interop/AppDriverOptions.cs`

Optional API/options model for ownership and pipe reuse if a public reusable
driver factory is added.

### `WpfPilot/Interop/ReusableNamedPipeServer.cs`

Reusable pipe server for the CLI path. Accepts sequential clients, handles
disconnects, and keeps the target listener alive.

### `WpfPilot/Interop/VisualTreeNodeDto.cs`

DTO for visual tree snapshots exposed to the CLI without reflection.

### `WpfPilot/Interop/VisualTreeSnapshot.cs`

DTO for a full snapshot: root IDs, node list, requested properties, and metadata.

### `WpfPilot/AppDriverPayload/ReusablePipeSession.cs`

Target-side session object for one reusable pipe. Owns connection handling,
command dispatch, stream subscriptions, and session counters.

### `WpfPilot/AppDriverPayload/ReusablePipeSessionRegistry.cs`

Static registry keyed by reusable pipe name. Prevents duplicate listeners for
the same target process and pipe.

### `WpfPilot/AppDriverPayload/Commands/HelloCommand.cs`

Handshake command. Returns protocol version, payload version, pipe name, and
whether the pipe is reusable.

### `WpfPilot/AppDriverPayload/Commands/CommandValueReader.cs`

Shared command payload reader used by target-side commands. Handles dictionary,
CLR object, `ExpandoObject`, and Newtonsoft dynamic/JObject-shaped command
values.

### `WpfPilot/AppDriverPayload/Commands/PingCommand.cs`

Lightweight health command. Verifies the payload can inspect app roots.

### `WpfPilot/AppDriverPayload/Commands/PipeStatusCommand.cs`

Returns listener status, busy state, sending state, active subscriptions, total
commands handled, and idle mode.

### `WpfPilot/AppDriverPayload/Commands/StartSendingCommand.cs`

Starts a connection-scoped stream such as visual tree snapshots or screenshots.

### `WpfPilot/AppDriverPayload/Commands/StopSendingCommand.cs`

Stops a stream subscription.

### `WpfPilot/AppDriverPayload/Streaming/StreamSubscription.cs`

Base class or interface for active stream subscriptions.

### `WpfPilot/AppDriverPayload/Streaming/VisualTreeStreamSubscription.cs`

Produces periodic visual tree stream messages.

### `WpfPilot/AppDriverPayload/Streaming/ScreenshotStreamSubscription.cs`

Produces periodic screenshot stream messages.

### `WpfPilot/AppDriverPayload/Streaming/EventLogStreamSubscription.cs`

Initial event-log stream implementation. Can start empty or minimal until richer
event hooks are added.

### `WpfPilot/AppDriverPayload/Streaming/StreamMessage.cs`

Payload DTO for outbound stream frames.

### `WpfPilot/Interop/StreamWriteLock.cs`

Serializes reusable pipe writes so command responses and stream messages do not
interleave.

### `WpfPilot/AppDriverPayload/Commands/KnownOperationCommand.cs`

Command for allow-listed safe operations.

### `WpfPilot/AppDriverPayload/Commands/KnownRoutedEventCommand.cs`

Command for allow-listed routed events.

## New Test Files

### `WpfPilot.Cli.Tests/WpfPilot.Cli.Tests.csproj`

Unit and integration test project for the CLI.

### `WpfPilot.Cli.Tests/CommandParsingTests.cs`

Tests command-line parsing and option binding.

### `WpfPilot.Cli.Tests/ResponseEnvelopeTests.cs`

Tests JSON envelope shape and error responses.

### `WpfPilot.Cli.Tests/ExitCodeMapperTests.cs`

Tests stable exit-code mapping.

### `WpfPilot.Cli.Tests/TargetResolverTests.cs`

Tests process resolution and ambiguous target handling.

### `WpfPilot.Cli.Tests/TreeSnapshotServiceTests.cs`

Tests tree shaping, paths, max depth, and property normalization.

### `WpfPilot.Cli.Tests/ElementResolverTests.cs`

Tests selector matching and ambiguity handling.

### `WpfPilot.Cli.Tests/SelectorSuggestionServiceTests.cs`

Tests selector generation and confidence scoring.

### `WpfPilot.Cli.Tests/CliIntegrationTests.cs`

Runs the expected agent workflow against representative `WpfPilot.ExampleApp`
data and verifies stable envelopes, action commands, pipe IDs, and target
survival.

### `WpfPilot.Cli.Tests/RealCliEndToEndTests.cs`

Launches `WpfPilot.ExampleApp`, runs the built `WpfPilot.Cli.exe` as a child
process, captures stdout/stderr/exit code, and cleans up spawned processes.
Covers the real CLI happy path, actions, screenshots, stream start envelopes,
selector targeting, stale action targets, and stable JSON failures.

### `WpfPilot.Cli.Tests/ActionCommandHandlerTests.cs`

Tests action command parsing, payload command creation, action gating, target
resolution, denied operations/events, and post-action response shape with fake
sessions.

### `WpfPilot.Tests/CommandValueReaderTests.cs`

Tests shared target-side payload value reading across dictionary/object/dynamic
command shapes.

### `WpfPilot.Tests/ProtocolCommandTests.cs`

Runs reusable protocol and payload command checks against `WpfPilot.ExampleApp`.

### `WpfPilot.Tests/ReusablePipeServerTests.cs`

Tests reusable server behavior inside the existing WpfPilot test project.

### `WpfPilot.Tests/ReusablePipeSessionTests.cs`

Tests target-side session registry, duplicate injection guard, and idle mode.

### `WpfPilot.Tests/StreamingCommandTests.cs`

Tests start/stop sending, stream cancellation, write serialization, and client
disconnect behavior.

## Existing Files To Edit

### `WpfPilot.sln`

Add `WpfPilot.Cli` and `WpfPilot.Cli.Tests`.

### `Directory.packages.props`

Add CLI parsing package version if `System.CommandLine` or another package is
used.

### `WpfPilot/AppDriver.cs`

Refactor to use shared connection ownership behavior while preserving current
public API.

### `WpfPilot/Interop/Injector.cs`

Add reusable CLI mode support when invoking `WpfPilot.Injector.exe`.

### `WpfPilot.Injector/Program.cs`

Pass through optional payload startup args such as `mode=ReusableCli`.

### `WpfPilot.Injector/Injector.cs`

Include optional startup args in the parameter string passed to the native
injection DLL.

### `WpfPilot/AppDriverPayload/AppDriverPayload.cs`

Parse startup mode, start existing one-off command loop for tests, and start or
reuse `ReusablePipeSession` for CLI mode.

### `WpfPilot/Interop/NamedPipeClient.cs`

Continues to serve normal request/response commands. `CliAppSession` owns the
streaming client path.

### `WpfPilot/Interop/NamedPipeServer.cs`

Keep current behavior for tests. Optionally share packing, command, and response
helpers with `ReusableNamedPipeServer`.

### `WpfPilot/AppDriverPayload/Commands/GetVisualTreeCommand.cs`

Optionally share snapshot DTO construction with CLI tree commands and streaming.

### `WpfPilot/AppDriverPayload/Commands/ScreenshotCommand.cs`

Optionally share screenshot capture logic with screenshot streaming.

### `WpfPilot/WpfPilot.csproj`

Usually SDK-style inclusion will pick up new `.cs` files automatically. Update
only if packaging or content metadata is needed.

### `WpfPilot.Tests/WpfPilot.Tests.csproj`

Include any new test dependencies or settings if needed.

### `WpfPilot.Cli/WpfPilot.Cli.csproj`

Publishes the CLI as an explicit framework-dependent artifact under
`artifacts/WpfPilot.Cli/<Configuration>`. The project also builds and copies
target-framework-specific WpfPilot payload folders for .NET Framework, .NET
Core 3.1, and modern .NET targets.

### `build.ps1` And `tools/Build/Build.cs`

The solution build includes the CLI and CLI tests. Publish the CLI artifact with
`dotnet publish WpfPilot.Cli/WpfPilot.Cli.csproj --configuration Release`.

### `Docs/CLIDesign/README.md`

Keep command behavior documentation synchronized with implementation.

### `Docs/CLIDesign/Architecture.md`

Keep architecture notes synchronized with actual class names.

### `Docs/CLIDesign/Milestones.md`

Track milestone completion and update file references as implementation evolves.
