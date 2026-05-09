# CLI Implementation Milestones

This plan breaks the CLI work into milestones. By the end of the final
milestone, `WpfPilot.Cli` should be usable by an LLM agent to inspect and
interact with a running WPF app through a reusable target-side pipe.

The tasks below expand the design in `README.md`, `Architecture.md`, and
`ProjectStructure.md`. Each task names the intended behavior, the likely files
to add or edit, and the tests or verification that should prove the work.

## Milestone 1: Project Skeleton And Contracts

Goal: create the CLI project, command surface, and shared DTO/response contracts
without changing target-process runtime behavior yet.

Tasks:

- [x] Scaffold the CLI and CLI test projects.
  - Do: add `WpfPilot.Cli` as an executable project, add `WpfPilot.Cli.Tests`,
    reference `WpfPilot`, choose the command parser package, and include both
    projects in solution/build orchestration.
  - Files: add `WpfPilot.Cli/WpfPilot.Cli.csproj`,
    `WpfPilot.Cli/Program.cs`, `WpfPilot.Cli.Tests/WpfPilot.Cli.Tests.csproj`;
    edit `WpfPilot.sln`, `Directory.packages.props`, and
    `tools/Build/Build.cs` if the existing build script should build/test the
    CLI.
  - Tests: `msbuild WpfPilot.sln` or `.\build.ps1 build` compiles the new
    projects; add an empty smoke test project run if needed.

- [x] Build the command tree and shared option binding.
  - Do: define the root command and planned subcommands: `processes`, `ping`,
    `pipe status`, `tree`, `find`, `node`, `props`, `selectors`, `screenshot`,
    `wait`, `stream`, `click`, `focus`, `type`, `key`, `set`, `raise`, and
    `invoke`. Bind common target, timeout, output, pretty JSON, diagnostics,
    injection, pipe ID, and action-gating options.
  - Files: add `WpfPilot.Cli/Commands/CliRootCommand.cs` and
    `WpfPilot.Cli/Commands/ICommandHandler.cs`; edit `Program.cs`.
  - Tests: add `WpfPilot.Cli.Tests/CommandParsingTests.cs` to verify command
    names, aliases/options, invalid option combinations, and help/usage wiring.

- [x] Add target selection and process discovery contracts.
  - Do: represent `--pid`, `--process`, `--window-title`, and `--pipe-id`;
    enforce exactly one target selector for app-attaching commands; implement
    `processes` without injecting into target processes.
  - Files: add `Targeting/TargetSelector.cs`, `Targeting/TargetInfo.cs`,
    `Targeting/TargetResolver.cs`, and
    `Commands/ProcessesCommandHandler.cs`.
  - Tests: add `TargetResolverTests.cs` for PID/name/window-title resolution,
    missing targets, ambiguous matches, default WPF-only process listing,
    `--show-all` process listing, and target
    metadata shape.

- [x] Add stable CLI response and error contracts.
  - Do: implement the JSON envelope with `ok`, `command`, `timestampUtc`,
    `target`, `data`, `error`, and `diagnostics`; keep stdout machine-readable
    and diagnostics on stderr; map known error codes to documented process exit
    codes.
  - Files: add `Output/CliResponseEnvelope.cs`, `Output/CliError.cs`,
    `Output/CliResponseFactory.cs`, `Output/CliOutput.cs`, and
    `Output/ExitCodeMapper.cs`.
  - Tests: add `ResponseEnvelopeTests.cs` and `ExitCodeMapperTests.cs` for
    success/error JSON shape, pretty JSON, diagnostics behavior, and exit codes
    `0` through `10`.

- [x] Add no-op command handlers for the planned command surface.
  - Do: create handler classes with typed option models and stable
    not-implemented responses so later milestones fill behavior without
    reshaping public CLI syntax.
  - Files: add handler files listed in `ProjectStructure.md` under
    `WpfPilot.Cli/Commands/*CommandHandler.cs`.
  - Tests: parsing tests should cover every command and verify unsupported
    commands return a stable CLI error envelope instead of stack traces.

## Milestone 2: WpfPilot Connection Refactor

Goal: split process ownership, injection, pipe naming, and pipe lifetime so the
CLI can attach without killing the target, while preserving `AppDriver`
behavior.

Tasks:

- [x] Introduce a shared app connection abstraction below `AppDriver`.
  - Do: move process, pipe client, ownership, and reusable-pipe state into an
    internal `AppConnection` or equivalent. `AppDriver` should wrap it with the
    same public behavior it has today.
  - Files: add `WpfPilot/Interop/AppConnection.cs`; edit
    `WpfPilot/AppDriver.cs` and any helper code currently responsible for
    process launch/attach and channel disposal.
  - Tests: existing `AppDriverTests` still pass; add assertions that
    `AppDriver.Launch` owns and kills launched apps exactly as before.

- [x] Add non-owning reusable attach options without changing default APIs.
  - Do: add internal options or a future public `AppDriverOptions` shape for
    ownership, pipe reuse, custom pipe names, and injection timeout. Default
    `AppDriver.Launch` and `AppDriver.AttachTo` behavior must remain unchanged.
  - Files: add `WpfPilot/Interop/AppDriverOptions.cs` if a public/options model
    is chosen; edit `AppDriver.cs` and `AppConnection.cs`.
  - Tests: add or extend `AppDriverTests` to verify non-owning/reusable cleanup
    closes the pipe but does not kill an attached target process.

- [x] Add deterministic CLI pipe naming and attach options.
  - Do: centralize `wpfpilot-cli-v1-pid-{processId}` naming and optional
    `--pipe-id` overrides; keep random pipe names for the existing one-off test
    path.
  - Files: add `WpfPilot.Cli/Connection/CliPipeName.cs` and
    `WpfPilot.Cli/Connection/CliAttachOptions.cs`; wire them into
    `CliAppSession` when that class lands.
  - Tests: add unit tests for default names, custom pipe IDs, invalid pipe IDs,
    and uniqueness across process IDs.

- [x] Extend injection argument plumbing for reusable CLI mode.
  - Do: carry optional payload startup arguments such as
    `pipeName?dllPath?mode=ReusableCli` from managed code through the injector
    launcher into the native injection DLL.
  - Files: edit `WpfPilot/Interop/Injector.cs`,
    `WpfPilot.Injector/Program.cs`, and `WpfPilot.Injector/Injector.cs`.
  - Tests: add focused tests or integration assertions that normal injection
    still uses the existing argument shape and CLI mode includes
    `mode=ReusableCli`.

## Milestone 3: Reusable Server Listener

Goal: install a target-side reusable pipe listener that survives short-lived CLI
processes and stays idle until explicitly asked to work.

Tasks:

- [x] Parse payload startup mode and branch between one-off and reusable paths.
  - Do: keep the existing test command loop when no mode is provided; start or
    reuse the CLI session when `mode=ReusableCli` is present.
  - Files: edit `WpfPilot/AppDriverPayload/AppDriverPayload.cs`; add
    `WpfPilot/AppDriverPayload/ReusablePipeSession.cs` and
    `ReusablePipeSessionRegistry.cs`.
  - Tests: add `WpfPilot.Tests/ReusablePipeSessionTests.cs` for mode parsing,
    one-off compatibility, and session lookup by pipe name.

- [x] Implement a reusable named pipe server.
  - Do: accept one active client at a time, process commands sequentially,
    treat disconnects as normal, then wait for the next client on the same pipe.
    If extending `NamedPipeServer`, keep the existing behavior intact.
  - Files: add `WpfPilot/Interop/ReusableNamedPipeServer.cs`; optionally factor
    shared packing/read/write helpers from `NamedPipeServer.cs`.
  - Tests: add `ReusablePipeServerTests.cs` for sequential clients,
    disconnect-before-command, command response framing, and one-command-at-a
    time behavior.

- [x] Guard duplicate reusable injections.
  - Do: maintain a static registry keyed by reusable pipe name so repeated
    injection attempts do not start multiple listeners in the same target
    process.
  - Files: add/edit `ReusablePipeSessionRegistry.cs` and
    `AppDriverPayload.cs`.
  - Tests: integration test two CLI-style attach attempts against the same
    `WpfPilot.ExampleApp` process and verify one installed listener handles both.

- [x] Prove the listener is idle and cheap while disconnected.
  - Do: ensure idle mode only waits for pipe clients/commands and maintains tiny
    metadata. It must not rebuild the visual tree, poll the dispatcher, capture
    screenshots, subscribe to events, or send messages without a client.
  - Files: `ReusablePipeSession.cs`, `ReusableNamedPipeServer.cs`, and any
    diagnostics counters needed for tests.
  - Tests: add idle-mode tests that assert no tree/screenshot/stream work runs
    before a command is received and after a command completes.

## Milestone 4: Session Protocol And Basic Commands

Goal: add the lightweight protocol that lets the CLI connect, verify
compatibility, and inspect reusable listener state.

Tasks:

- [x] Add target-side session protocol commands.
  - Do: implement `HelloCommand`, `PingCommand`, and `PipeStatusCommand`.
    `HelloCommand` returns protocol version, payload version, pipe name, and
    `IsReusable`; `PingCommand` verifies app-root inspection; `PipeStatusCommand`
    returns busy/sending/subscription/counter/idle metadata.
  - Files: add `WpfPilot/AppDriverPayload/Commands/HelloCommand.cs`,
    `PingCommand.cs`, and `PipeStatusCommand.cs`; edit command dispatch in
    `AppDriverPayload` or `ReusablePipeSession`.
  - Tests: add protocol tests for successful handshake, protocol mismatch,
    ping root-count metadata, status values, and target-process exit handling.

- [x] Implement `CliAppSession` connect-or-inject behavior.
  - Do: resolve the target, try the deterministic pipe first, inject only when
    allowed and needed, perform `HelloCommand`, send normal request/response
    commands, and dispose only the CLI-side pipe.
  - Files: add `WpfPilot.Cli/Connection/CliAppSession.cs`; edit
    `TargetResolver.cs`, `CliAttachOptions.cs`, and `CliPipeName.cs` as needed.
  - Tests: add connection tests that cover pipe reuse without reinjection,
    `--no-inject`, attach timeout, pipe unavailable, and target process exit.

- [x] Implement `ping` and `pipe status` CLI commands.
  - Do: wrap protocol responses in the standard CLI JSON envelope, include
    target metadata, and map attach/protocol failures to documented error codes.
  - Files: edit/add `Commands/PingCommandHandler.cs` and
    `Commands/PipeStatusCommandHandler.cs`.
  - Tests: add command tests for success JSON, inactive pipe with injection,
    inactive pipe with `--no-inject`, pipe busy, and stderr/stdout separation.

## Milestone 5: Visual Tree Read Commands

Goal: provide the core read-only inspection commands used by agents while
limiting output and avoiding reflection against `Element` internals.

Tasks:

- [x] Expose visual tree snapshot DTOs from `WpfPilot`.
  - Do: add DTOs that include target ID, type, parent/child links, root IDs,
    requested properties, and metadata. Reuse `GetVisualTreeCommand` and tree
    service internals instead of having the CLI reflect over `Element`.
  - Files: add `WpfPilot/Interop/VisualTreeNodeDto.cs` and
    `WpfPilot/Interop/VisualTreeSnapshot.cs`; edit
    `AppDriverPayload/Commands/GetVisualTreeCommand.cs` and supporting tree
    conversion code.
  - Tests: add WpfPilot tests that snapshot `WpfPilot.ExampleApp`, verify node
    IDs/links/properties, and preserve existing `Element` APIs.

- [x] Implement CLI tree shaping.
  - Do: convert raw snapshots into flat or nested output; compute depth, index,
    root IDs, generated paths, selected properties, max depth, hidden filtering,
    and output limits.
  - Files: add `WpfPilot.Cli/Services/TreeSnapshotService.cs` and edit
    `Commands/TreeCommandHandler.cs`.
  - Tests: add `TreeSnapshotServiceTests.cs` for flat/nested shape, paths,
    max-depth, property normalization, truncation, and default compact property
    set.

- [x] Implement `find`.
  - Do: search snapshots by type, type substring, `Name`, automation ID, text,
    exact properties, contains filters, regex filters, visible/enabled flags,
    case sensitivity, limit, include options, and `--require-match`.
  - Files: edit `Commands/FindCommandHandler.cs`; add reusable filter helpers if
    needed under `Targeting` or `Services`.
  - Tests: add find tests for every filter type, zero-match success,
    `--require-match` exit code `8`, truncation, and included path/properties.

- [x] Implement `node`, `props`, and `selectors`.
  - Do: return a single node by `TargetId`, optional ancestors/children/subtree,
    requested property values, and confidence-scored selector suggestions that
    prefer automation ID, automation name, `Name`, `Uid`, text/content/header,
    then structural path.
  - Files: edit `NodeCommandHandler.cs`, `PropsCommandHandler.cs`, and
    `SelectorsCommandHandler.cs`; add
    `Services/SelectorSuggestionService.cs`.
  - Tests: add `SelectorSuggestionServiceTests.cs` and node/props tests for
    stale target IDs, missing properties, ancestor/child output, and confidence
    ordering.

- [x] Validate representative ExampleApp JSON output.
  - Do: add integration or golden-shape assertions for `tree`, `find`, `node`,
    `props`, and `selectors` against `WpfPilot.ExampleApp`; avoid brittle full
    snapshots by asserting stable fields and envelope structure.
  - Files: add tests under `WpfPilot.Cli.Tests/CliIntegrationTests.cs` or
    command-specific integration files.
  - Tests: run read-only CLI commands repeatedly and verify the target stays
    alive and the reusable pipe remains installed.

## Milestone 6: Screenshot And Wait Commands

Goal: round out read-only workflows that agents commonly need for visual
inspection and synchronization.

Tasks:

- [x] Implement `screenshot`.
  - Do: capture the main window or selected target element; support image
    formats, writing to disk, returning base64 JSON, path metadata, dimensions,
    byte count, and stable error responses for missing targets.
  - Files: edit `Commands/ScreenshotCommandHandler.cs`; add
    `Services/ScreenshotFileService.cs`; optionally share capture logic from
    `WpfPilot/AppDriverPayload/Commands/ScreenshotCommand.cs`.
  - Tests: add screenshot tests for file output, base64 output, format metadata,
    element target capture, invalid paths, and target-not-found errors.

- [x] Implement `wait`.
  - Do: poll repeated tree snapshots until find-style filters match; support
    timeout, interval, visible/enabled requirements, match count, and
    `--require-match` semantics without leaving background work running.
  - Files: edit `Commands/WaitCommandHandler.cs`; reuse find filter helpers and
    `TreeSnapshotService`.
  - Tests: add wait tests for immediate success, delayed success, timeout,
    require-match exit code, visible/enabled filters, and cancellation.

- [x] Verify read-only commands leave the reusable listener idle.
  - Do: after `tree`, `find`, `node`, `props`, `selectors`, `screenshot`, and
    `wait`, confirm the target-side listener is still installed, has no active
    subscriptions, and can serve another command without reinjection.
  - Files: integration tests plus any status counters in `PipeStatusCommand`.
  - Tests: add CLI integration tests that call `pipe status` after each
    read-only command.

## Milestone 7: Action Commands

Goal: expose explicit test-like interactions through the CLI with safe target
resolution, clear action gating, and stable action responses.

Tasks:

- [x] Implement shared element targeting for actions.
  - Do: support `--target-id` and find-style selector filters; resolve exactly
    one element by default; support `--first`, `--index`, `--require-visible`,
    and `--require-enabled`; return `no-match`, `ambiguous-target`, or
    `stale-target` with candidate details.
  - Files: add `Targeting/ElementSelector.cs` and
    `Targeting/ElementResolver.cs`; reuse `TreeSnapshotService` and find
    filters.
  - Tests: add `ElementResolverTests.cs` for exact matches, ambiguous matches,
    stale IDs, first/index selection, and visible/enabled requirements.

- [x] Add action gating and common response shape.
  - Do: implement normal and strict action modes; require explicit action
    commands, support `--allow-actions` or environment opt-in for strict mode,
    require `--allow-arbitrary-invoke` for arbitrary expressions, and include
    resolved-target plus optional `--after none|target|tree` snapshots.
  - Files: edit `CliRootCommand.cs`, action handlers, `KnownOperations.cs`, and
    response DTOs as needed.
  - Tests: add tests for missing gates, allowed gates, arbitrary invoke denial,
    after-snapshot behavior, and consistent action JSON.

- [x] Implement `click`, `focus`, `type`, and `key`.
  - Do: reuse existing protocol where possible: `ClickCommand` for left/right
    click, `RaiseEventCommand` for double-click, `InvokeCommand` or later
    focused command for focus/element typing, and client-side physical keyboard
    input for `key` and physical-mode `type`.
  - Files: edit `ClickCommandHandler.cs`, `FocusCommandHandler.cs`,
    `TypeCommandHandler.cs`, `KeyCommandHandler.cs`; add
    `Services/PhysicalInputService.cs`.
  - Tests: integration tests against `WpfPilot.ExampleApp` verify click effects,
    focus state, text input, key sequences, foreground behavior, and target
    process survival.

- [x] Implement `set`, `raise`, and safe `invoke`.
  - Do: reuse `SetPropertyCommand`; expose allow-listed routed events for
    `raise`; expose allow-listed operations such as `BringIntoView`, `Focus`,
    `Select`, `Expand`, `Collapse`, `Check`, and `Uncheck`; keep arbitrary
    expression invoke behind an explicit advanced flag.
  - Files: edit `SetCommandHandler.cs`, `RaiseCommandHandler.cs`,
    `InvokeCommandHandler.cs`; add `Protocol/KnownOperations.cs` and
    `Utilities/JsonValueParser.cs`; optionally add focused payload commands
    `KnownOperationCommand.cs` and `KnownRoutedEventCommand.cs`.
  - Tests: integration tests for string and JSON scalar `set`, allow-listed
    events, denied unknown events, safe operations, denied arbitrary invoke, and
    explicit arbitrary invoke when enabled.

## Milestone 8: Client-Controlled Streaming

Goal: add long-lived streaming only while a connected client explicitly requests
it, and ensure streams stop on command, cancellation, or disconnect.

Tasks:

- [x] Add payload start/stop sending protocol.
  - Do: implement `StartSendingCommand` and `StopSendingCommand` with
    connection-scoped subscription IDs; return stream kind, started/stopped
    status, and errors for unknown subscriptions.
  - Files: add
    `WpfPilot/AppDriverPayload/Commands/StartSendingCommand.cs`,
    `StopSendingCommand.cs`, `Streaming/StreamSubscription.cs`, and
    `Streaming/StreamMessage.cs`.
  - Tests: add `StreamingCommandTests.cs` for start, stop, duplicate stop,
    unknown subscription, and status reporting in `PipeStatusCommand`.

- [x] Implement stream production and write serialization.
  - Do: run stream work on cancellable background tasks; cancel on stop and
    client disconnect; serialize all pipe writes so command responses and stream
    messages never interleave.
  - Files: add `VisualTreeStreamSubscription.cs`,
    `ScreenshotStreamSubscription.cs`, `EventLogStreamSubscription.cs`, and
    `StreamWriteLock.cs`; edit `ReusablePipeSession.cs`.
  - Tests: add tests for disconnect cancellation, idle-after-stop, writer-lock
    ordering, no orphan background tasks, and no idle visual tree/screenshot
    work after cancellation.

- [x] Implement CLI `stream` command start, cancellation, and cleanup behavior.
  - Do: send `StartSendingCommand`, print the initial success envelope, read
    stream envelopes until Ctrl+C or `--duration-ms`, then send
    `StopSendingCommand` when possible. Support `visual-tree`,
    `visual-tree-delta`, `screenshot`, and `event-log` command shapes.
  - Files: edit `Commands/StreamCommandHandler.cs`; add
    `Protocol/StreamEnvelope.cs`, `Protocol/StartSendingRequest.cs`,
    `Protocol/StopSendingRequest.cs`, and `Utilities/Cancellation.cs`; extend
    `NamedPipeClient` or `CliAppSession` with streaming reads.
  - Tests: CLI tests for duration stop and Ctrl+C-style cancellation, target-side
    tests for disconnect cleanup and serialized writes, and real CLI tests for
    stream start envelopes and idle cleanup after short duration runs.

- [x] Complete real CLI stream payload verification.
  - Do: prove real `visual-tree`, `visual-tree-delta`, `screenshot`, and
    `event-log` streams emit the documented message envelopes and final stop
    envelopes, including screenshot byte metadata and initial full-snapshot
    fallback for `visual-tree-delta`.
  - Files: `RealCliEndToEndTests.cs`, `ReusableNamedPipeServer.cs`,
    `StreamSubscription.cs`, and `CliAppSession.cs`.
  - Tests: real CLI assertions for stream message shape, stop envelope shape,
    screenshot stream metadata, event-log heartbeat payload shape, and pipe
    status after duration-limited real streams.

## Milestone 9: Reliability, Packaging, And Documentation

Goal: finish the application end to end and make it usable outside the test
suite.

Tasks:

- [x] Add end-to-end CLI workflow coverage.
  - Do: run the built CLI against `WpfPilot.ExampleApp` through the expected
    agent workflow: `processes`, `ping`, `tree`, `find`, `node`, `selectors`,
    `click`, `type`, `key`, and `pipe status`.
  - Files: add or expand `WpfPilot.Cli.Tests/CliIntegrationTests.cs`; add test
    helpers for launching ExampleApp and capturing stdout/stderr/exit code.
  - Tests: verify stable JSON, target process remains alive, repeated commands
    reuse the same pipe, no unnecessary reinjection occurs, and failures return
    documented errors.

- [x] Harden failure handling and diagnostics.
  - Do: cover target not found, ambiguous target, unsupported target, injection
    failed, pipe failed, pipe busy, command timeout, target exited,
    stale-target, no-match, invalid arguments, and unexpected exceptions.
  - Files: edit handlers, `CliAppSession`, `CliResponseFactory`,
    `CliOutput`, and `ExitCodeMapper`.
  - Tests: add negative-path tests for every documented error and exit code;
    verify stdout remains parseable JSON and debug traces go to stderr.

- [x] Package or publish the CLI intentionally.
  - Do: decide whether the CLI ships in the NuGet package, build artifacts, or
    both; include the executable, dependencies, and any runtime config needed
    for supported target frameworks.
  - Files: edit `WpfPilot.Cli/WpfPilot.Cli.csproj`, `WpfPilot/WpfPilot.csproj`,
    packaging metadata, and `tools/Build/Build.cs`.
  - Tests: run package/build verification and, if packaged, install/use the
    generated package or artifact in an isolated output folder.

- [x] Update documentation to match the implementation.
  - Do: refresh command examples, output envelopes, exit codes, troubleshooting,
    project structure, architecture names, and this milestone checklist. Remove
    design-only notes that no longer match code.
  - Files: edit `Docs/CLIDesign/README.md`,
    `Docs/CLIDesign/Architecture.md`,
    `Docs/CLIDesign/ProjectStructure.md`,
    `Docs/CLIDesign/Milestones.md`, and `Docs/HowToBuildAndTest.md` if build
    or test commands changed.
  - Tests: documentation review plus command-help snapshots where useful.

- [x] Run and record final verification.
  - Do: run the full supported build and test matrix, including existing
    WpfPilot tests, CLI unit tests, CLI integration tests, and package checks.
  - Files: update verification notes in docs or release notes as appropriate.
  - Tests: record exact commands and any skipped target frameworks/runtimes.

At the end of this milestone, the verified functionality is reusable pipe
attach, read-only inspection, explicit actions, stable JSON output, documented
exit codes, packaging, and preservation of the existing WpfPilot test API
behavior. Remaining follow-up work is limited to cancellation/status edge cases
and target-exit attach coverage tracked in `FollowupTasks.md`.
