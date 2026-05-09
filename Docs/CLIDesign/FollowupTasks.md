# CLI Follow-up Tasks

Created: 2026-05-08

This checklist tracks the work needed after `ImplementationReview.md`. Items
include both product fixes and the test coverage needed to prove the fixes
against the real CLI executable, not just fake sessions.

Progress note, 2026-05-08: completed items below were verified with focused
unit/integration tests plus manual published-CLI smoke runs against
`WpfPilot.ExampleApp`. Streaming no longer hangs on short duration runs.

Progress note, 2026-05-08: added `RealCliEndToEndTests`, which launches the
example app, runs the built CLI executable out of the test output directory,
captures stdout/stderr/exit codes, and cleans up spawned processes. These tests
currently prefer the x64 net8.0 ExampleApp artifact when present.

Progress note, 2026-05-08: added process-exit and stream-timeout coverage,
duration/cancellation stop-path tests, target-side stream cleanup tests,
concurrent duplicate-session tests, pipe write-serialization tests, and
published CLI packaging verification. Concurrent real CLI clients are documented
as waiting on the single reusable pipe rather than returning `pipe-busy`.

Progress note, 2026-05-08: fixed real reusable-pipe streaming so active stream
messages are delivered while the same pipe remains open for `StopSendingCommand`.
Real CLI coverage now verifies start, message, and stop envelopes for
`visual-tree`, `visual-tree-delta`, `screenshot`, and `event-log`, including
initial full-snapshot fallback, screenshot byte metadata, event-log heartbeat
payloads, and idle pipe status after duration expiry and abrupt client
disconnect.

## Highest Priority

- [x] Fix the CLI-to-payload command payload boundary so all target-side
  commands can read values sent by `CliAppSession.CreateCommand`.
- [x] Add shared target-side command value helpers that support
  `IDictionary<string, object>`, CLR command DTOs, `ExpandoObject`, and
  Newtonsoft dynamic/JObject-style values consistently.
- [x] Update `ScreenshotCommand`, `ClickCommand`, `FocusCommand`,
  `TypeTextCommand`, `KeyPressCommand`, `SetPropertyCommand`,
  `KnownRoutedEventCommand`, `KnownOperationCommand`, and `InvokeCommand` to use
  the shared command value helpers.
- [x] Add unit tests for the shared command value helpers covering dictionary,
  anonymous object, ExpandoObject, missing values, string values, arrays, and
  numeric values.
- [x] Add target-side command tests proving each affected command can read a
  dictionary-shaped payload.
- [x] Ensure target-side command errors are converted into stable CLI JSON
  envelopes instead of unhandled exception text.
- [x] Add tests that intentionally trigger target-side command errors and assert
  stdout remains parseable JSON, stderr contains diagnostics only when expected,
  and exit codes match the documented mapping.

## Real CLI End-to-End Coverage

- [x] Add an integration test harness that launches `WpfPilot.ExampleApp`, runs
  the built or published `WpfPilot.Cli.exe` as a child process, captures
  stdout/stderr/exit code, and cleans up all spawned processes.
- [x] Add a real CLI happy-path workflow test covering `processes`, `ping`,
  `tree`, `find`, `node`, `props`, `selectors`, `screenshot`, `wait`,
  `pipe status`, and target survival.
- [x] Add real CLI action workflow tests for `click`, `focus`, `type`, `key`,
  `set`, `raise`, and `invoke` against `WpfPilot.ExampleApp`.
- [x] Add real CLI streaming tests for `stream visual-tree`,
  `stream visual-tree-delta`, `stream screenshot`, and `stream event-log`.
- [x] Add real CLI negative-path tests for target-not-found, ambiguous-target,
  no-match, stale-target, invalid arguments, invalid screenshot format or path,
  invalid key names, unknown routed events, unknown invoke operations, command
  timeout, and target process exit.
- [x] Add tests proving repeated real CLI invocations reuse the same reusable
  pipe and do not kill the target process.
- [x] Add tests proving read-only real CLI commands leave `pipe status` idle
  with no active subscriptions.
- [x] Add tests proving action and screenshot real CLI failures return stable
  JSON envelopes rather than native process crash output.

## Screenshot

- [x] Fix `screenshot --base64` against the real published CLI.
- [x] Fix `screenshot --out <path>` against the real published CLI.
- [x] Fix element-target screenshots against the real published CLI.
- [x] Add real CLI tests for base64 output, file output, format metadata,
  dimensions, byte count, target element capture, stale target errors, and
  invalid output paths.
- [x] Add tests proving screenshot commands leave the reusable listener idle
  after completion.

## Actions

- [x] Fix real CLI `click --target-id <id>` against `WpfPilot.ExampleApp`.
- [x] Add support for the documented double-click behavior.
- [x] Decide and document whether `--button` accepts lower-case values, current
  `Left`/`Right` values, or both; update parser/tests accordingly.
- [x] Fix real CLI `focus --target-id <id>`.
- [x] Fix real CLI `type --target-id <id> --text <text>`.
- [x] Implement `type --clear-first`.
- [x] Define and test physical typing behavior when no `--target-id` is
  provided.
- [x] Fix real CLI `key --keys <sequence>`.
- [x] Implement key combo parsing such as `LeftCtrl+A`.
- [x] Implement sequential key groups separated by commas.
- [x] Implement or deliberately remove `key --foreground`.
- [x] Implement or deliberately remove `key --delay-ms`.
- [x] Fix real CLI `set --target-id <id> --property <name> --value <value>`.
- [x] Add JSON scalar parsing for `set` values or update the docs to say values
  are strings only.
- [x] Fix real CLI `raise --target-id <id> --event Click`.
- [x] Fix real CLI `raise --target-id <id> --event MouseDoubleClick`.
- [x] Add tests for denied unknown routed events.
- [x] Fix real CLI safe `invoke --operation <name>`.
- [x] Add tests for each allow-listed safe operation:
  `BringIntoView`, `Focus`, `Select`, `Expand`, `Collapse`, `Check`, and
  `Uncheck`.
- [x] Add tests for denied unknown safe operations.
- [x] Fix and test arbitrary `invoke --code <payload>` with
  `--allow-arbitrary-invoke`.
- [x] Add tests proving arbitrary invoke is denied without
  `--allow-arbitrary-invoke`.
- [x] Add tests proving strict action mode requires `--allow-actions` or the
  documented environment opt-in.
- [x] Implement `--after target` snapshots for action responses.
- [x] Implement `--after tree` snapshots for action responses.
- [x] Add tests proving `--after none|target|tree` responses match the
  documented shape.
- [x] Ensure action responses include `resolvedTarget` for every target-based
  action.
- [x] Add tests for stale target IDs on every target-based action.

## Action Selector Targeting

- [x] Wire find-style selector options into action commands:
  `--type`, `--type-contains`, `--name`, `--automation-id`, `--text`, `--prop`,
  `--contains`, and `--regex`.
  `type --text` remains the typed payload; text-based type target selection is
  covered by property filters such as `--contains Text=value`.
- [x] Wire `--first` into action commands.
- [x] Wire `--index <int>` into action commands.
- [x] Wire `--require-visible` into action commands.
- [x] Wire `--require-enabled` into action commands.
- [x] Update action handlers to use `ElementResolver` for both `--target-id`
  and selector-based targeting.
- [x] Add parser tests for every action selector option on each action command.
- [x] Add handler tests proving selector-based actions send commands to the
  resolved target ID.
- [x] Add real CLI tests proving selector-based action targeting works against
  `WpfPilot.ExampleApp`.
- [x] Add real CLI tests for selector ambiguity, `--first`, `--index`,
  no-match, require-visible, and require-enabled.

## Streaming

- [x] Debug and fix the real CLI hang with
  `stream visual-tree --duration-ms 150 --interval-ms 50`.
- [x] Ensure `--duration-ms` always sends `StopSendingCommand` before exit when
  the pipe is still connected.
- [ ] Ensure Ctrl+C cancellation sends `StopSendingCommand` before exit when
  possible.
- [x] Ensure abrupt client disconnect cancels all connection-scoped
  subscriptions on the target side.
- [x] Ensure `pipe status` reports no active subscriptions after stream
  duration expiry and abrupt client disconnect.
- [ ] Ensure `pipe status` reports no active subscriptions after real Ctrl+C
  cancellation.
- [x] Add real CLI tests for stream start envelope shape.
- [x] Add real CLI tests for stream message envelope shape.
- [x] Add real CLI tests for stream stop envelope shape.
- [x] Add real CLI tests for `visual-tree-delta` fallback behavior.
- [x] Add real CLI tests for screenshot stream metadata and byte counts.
- [x] Add real CLI tests for event-log heartbeat or event payload shape.
- [x] Add target-side tests proving stream background tasks do not continue
  after stop or disconnect.
- [x] Add target-side tests proving command responses and stream messages do
  not interleave on the pipe.

## Read-only Command Gaps

- [x] Implement or remove/document the missing `tree --root <targetId>` option.
- [x] Implement or remove/document the missing `tree --include-path` option.
- [x] Implement `tree --props default`.
- [x] Implement `tree --props none`.
- [x] Add tests for tree root filtering, include-path behavior, default props,
  and no props.
- [x] Decide whether `find --prop`, `--contains`, and `--regex` should be
  repeatable as documented or remain semicolon-separated; update code/docs.
- [x] Add parser and handler tests for the chosen property filter syntax.
- [x] Implement or remove/document `find --include children`.
- [x] Implement or remove/document `find --include ancestors`.
- [x] Add tests for `find --include children` and `find --include ancestors` if
  kept.
- [x] Implement `node --props <csv|default>`.
- [x] Implement `node --subtree-depth <int>`.
- [x] Add tests for node property selection and subtree-depth limiting.
- [x] Add real CLI tests for `node`, `props`, and `selectors` against actual
  ExampleApp target IDs returned by `find`.
- [x] Add real CLI tests for `wait` immediate success, delayed success,
  timeout success-without-require-match, timeout no-match with
  `--require-match`, visible filters, enabled filters, and cancellation.

## Output, Diagnostics, and Metadata

- [x] Improve `--format text` output to match the useful human-readable
  examples in the design, or update the docs to describe the current minimal
  output.
- [x] Add tests for text output for success and error responses for representative
  commands.
- [x] Decide whether `--debug` should include stack traces/details in JSON,
  stderr, or both.
- [x] Implement and test `--debug` diagnostics behavior.
- [x] Improve target architecture detection beyond returning `unknown` for most
  external processes, or update examples/docs to reflect current behavior.
- [x] Add tests for target metadata shape from the real CLI where feasible.
- [x] Ensure all common options documented in `README.md` are either implemented
  or explicitly removed from documentation.

## Reusable Pipe Reliability

- [x] Add tests for `--no-inject` against the real CLI when the reusable pipe is
  inactive.
- [x] Add tests for `--no-inject` against the real CLI when the reusable pipe is
  already active.
- [x] Add real CLI tests for target process exit during a command.
- [ ] Add real CLI tests for target process exit during attach.
- [x] Add tests for pipe busy behavior with two concurrent real CLI clients, or
  document that the second client waits instead of returning `pipe-busy`.
- [x] Add tests proving duplicate reusable injection does not start multiple
  target-side listeners for the same pipe.
- [x] Add tests proving `CliAppSession.Dispose` closes only the client pipe and
  never kills the target app.

## Packaging and Build

- [x] Add a CI/build target that publishes the CLI artifact intentionally.
- [x] Add a package/publish verification test that checks the artifact contains
  `WpfPilot.Cli.exe`, runtime config, dependencies, `WpfPilot.dll`,
  target-framework-specific payload folders, and injector resources for
  x86/x64.
- [x] Add a real published-artifact smoke test that runs from
  `artifacts/WpfPilot.Cli/<Configuration>`.
- [x] Document the exact supported build/test/publish commands in
  `Docs/HowToBuildAndTest.md` or the CLI design docs.

## Documentation Cleanup

- [x] Update `README.md` to match implemented command options and response
  shapes after fixes land.
- [x] Update `Architecture.md` to distinguish implemented behavior from
  planned/future behavior.
- [x] Update `ProjectStructure.md` to reflect any added test harness files and
  helper classes.
- [x] Update `Milestones.md` so checkboxes represent verified behavior, not
  intended behavior.
- [x] Add final verification notes with exact commands, target frameworks,
  platform, and any skipped scenarios.
