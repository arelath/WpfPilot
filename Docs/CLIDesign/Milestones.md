# CLI Implementation Milestones

This plan breaks the CLI work into milestones. By the end of the final
milestone, `WpfPilot.Cli` should be usable by an LLM agent to inspect and
interact with a running WPF app through a reusable target-side pipe.

## Milestone 1: Project Skeleton And Contracts

Goal: create the CLI project and shared DTO/command contracts without changing
runtime behavior yet.

Tasks:

- Add a new `WpfPilot.Cli` executable project to the solution.
- Add command-line parsing with a stable command tree.
- Add common options: target selector, timeout, output format, pretty JSON,
  debug diagnostics, custom pipe ID, and action gating.
- Add `TargetSelector`, `TargetInfo`, `CliAttachOptions`, and basic response
  envelope DTOs.
- Add `CliResponseFactory`, `CliOutput`, and `ExitCodeMapper`.
- Add stub command handlers for the planned commands.
- Add unit tests for argument parsing, response envelopes, and exit-code
  mapping.
- Update build files so the CLI project compiles in supported target frameworks.

## Milestone 2: WpfPilot Connection Refactor

Goal: separate reusable/non-owning connection behavior from the current
`AppDriver` ownership model.

Tasks:

- Introduce an internal `AppConnection` or equivalent connection abstraction.
- Move shared process, injection, pipe creation, and pipe disposal logic behind
  the connection abstraction.
- Preserve existing `AppDriver.Launch` and `AppDriver.AttachTo` behavior.
- Add options or internal APIs for non-owning attach.
- Add deterministic CLI pipe naming through a helper such as `CliPipeName`.
- Add tests that verify launched app disposal still kills the launched process.
- Add tests that verify non-owning/reusable attach cleanup does not kill the
  target process.

## Milestone 3: Reusable Server Listener

Goal: install a target-side reusable pipe listener that remains open while idle.

Tasks:

- Add a reusable pipe mode to payload startup arguments.
- Add a target-side session registry keyed by pipe name.
- Add `ReusablePipeSession` or equivalent payload-side session class.
- Add `ReusableNamedPipeServer` or an explicit reusable mode to
  `NamedPipeServer`.
- Make the reusable listener accept sequential client connections.
- Treat client disconnects as normal and return to waiting for the next client.
- Guard duplicate injections so the same reusable pipe does not start multiple
  listeners.
- Ensure the idle listener does not rebuild trees, poll the dispatcher, take
  screenshots, or subscribe to events.
- Add integration tests proving two separate CLI-style clients reuse the same
  installed payload.

## Milestone 4: Session Protocol

Goal: add the lightweight protocol commands needed to manage and inspect the
reusable listener.

Tasks:

- Add `HelloCommand` for protocol/version handshake.
- Add `PingCommand` for lightweight target health checks.
- Add `PipeStatusCommand` for listener state, busy state, sending state, active
  subscriptions, and total command count.
- Add client-side request/response helpers in `CliAppSession`.
- Map session protocol errors to CLI error envelopes.
- Add tests for protocol version mismatch, unavailable target, pipe busy, and
  target process exit.
- Implement CLI `ping` and `pipe status` commands.

## Milestone 5: Visual Tree Read Commands

Goal: provide the core read-only inspection commands used by agents.

Tasks:

- Add a DTO-returning visual tree snapshot API so the CLI does not use
  reflection against `Element`.
- Implement `TreeSnapshotService`.
- Implement `tree` with flat and nested shapes, selected properties, max depth,
  path generation, and output limiting.
- Implement `find` with type, name, automation ID, text, property, contains, and
  regex filters.
- Implement `node` with ancestors, children, and limited subtree output.
- Implement `props` for selected property values.
- Implement `selectors` with confidence-scored selector suggestions.
- Add tests for tree shaping, filtering, path generation, and selector
  generation.
- Validate JSON output against representative ExampleApp snapshots.

## Milestone 6: Screenshot And Wait Commands

Goal: round out read-only workflows that agents commonly need.

Tasks:

- Implement `screenshot` for main window and target element capture.
- Support writing images to disk and returning base64 JSON.
- Implement `wait` using repeated tree snapshots and `find` filters.
- Add timeout, interval, visible, and enabled options to `wait`.
- Add tests for screenshot response metadata.
- Add tests for `wait` success, timeout, and require-match behavior.
- Ensure all read-only commands leave the reusable listener installed and idle
  after completion.

## Milestone 7: Action Commands

Goal: expose explicit test-like interactions through the CLI.

Tasks:

- Implement shared `ElementSelector` and `ElementResolver`.
- Implement `click` with left, right, and double-click support.
- Implement `focus`.
- Implement `type` in element mode and physical mode.
- Implement `key` using client-side physical keyboard input.
- Implement `set` with string and JSON scalar values.
- Implement `raise` for allow-listed routed events.
- Implement `invoke` for allow-listed safe operations.
- Add explicit gating for high-risk actions and arbitrary invoke.
- Return resolved-target details and optional post-action snapshots.
- Add integration tests against `WpfPilot.ExampleApp` for each action command.

## Milestone 8: Client-Controlled Streaming

Goal: add long-lived streaming only when a client explicitly requests it.

Tasks:

- Add `StartSendingCommand` and `StopSendingCommand`.
- Add connection-scoped subscription tracking.
- Add cancellation on `StopSendingCommand`.
- Add automatic cancellation on client disconnect.
- Serialize all pipe writes so command responses and stream messages do not
  interleave.
- Implement `stream visual-tree`.
- Implement `stream screenshot`.
- Define initial support for `visual-tree-delta` and `event-log`; these may
  return full snapshots or empty event sets until richer tracking is added.
- Add CLI cancellation handling so Ctrl+C sends `StopSendingCommand` when
  possible.
- Add tests proving idle mode does no extra work after a stream stops.
- Add tests proving disconnect cancels subscriptions.

## Milestone 9: Reliability, Packaging, And Documentation

Goal: finish the application end to end and make it usable outside the test
suite.

Tasks:

- Add end-to-end tests that run the packaged CLI against `WpfPilot.ExampleApp`.
- Verify repeated CLI invocations reuse the installed pipe and do not reinject
  unnecessarily.
- Verify the target application keeps running after every CLI command.
- Verify failures return stable JSON errors and documented exit codes.
- Add CLI help text examples for common agent workflows.
- Add troubleshooting guidance for injection, permissions, app exit, pipe busy,
  stale target IDs, and unsupported frameworks.
- Update NuGet/package or build artifacts to include the CLI if desired.
- Review `Docs/CLIDesign/README.md`, `Architecture.md`, and this milestone plan
  against the final implementation.
- Remove or update any design-only notes that no longer match the code.
- Run the full test suite and record the final verification commands.

At the end of this milestone, all planned CLI functionality should be complete:
reusable pipe attach, read-only inspection, explicit actions, client-controlled
streaming, stable JSON output, documented exit codes, and preservation of the
existing WpfPilot test API behavior.
