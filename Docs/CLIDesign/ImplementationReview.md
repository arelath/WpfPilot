# CLI Implementation Review

Review date: 2026-05-08

## Verdict

The CLI is not fully implemented, not fully tested end to end, and does not yet
match the complete design in this folder.

The reusable attach foundation and much of the read-only visual tree workflow
are present. `processes`, `ping`, `pipe status`, `tree`, `find`, `node`,
`props`, `selectors`, and `wait` have real handlers and meaningful unit tests.
The publish artifact also builds and includes the injector resources.

However, several documented command groups are only partially wired, and some
important commands fail when run as the real packaged CLI against
`WpfPilot.ExampleApp`. The milestone checklist should be treated as overly
optimistic until these gaps are fixed and covered by real CLI integration tests.

## What I Checked

Documents reviewed:

- `Docs/CLIDesign/README.md`
- `Docs/CLIDesign/Architecture.md`
- `Docs/CLIDesign/ProjectStructure.md`
- `Docs/CLIDesign/Milestones.md`

Code areas checked:

- `WpfPilot.Cli` command tree, handlers, output envelopes, target resolution,
  session attach, services, and protocol DTOs.
- `WpfPilot` reusable pipe infrastructure, payload command dispatch,
  visual-tree DTOs, screenshot/action commands, and streaming subscriptions.
- `WpfPilot.Cli.Tests` and CLI-related `WpfPilot.Tests`.

Verification run:

```powershell
dotnet test WpfPilot.Cli.Tests/WpfPilot.Cli.Tests.csproj --configuration Debug --no-restore
```

Result: 88 passed, 0 failed.

```powershell
dotnet test WpfPilot.Tests/WpfPilot.Tests.csproj --framework net8.0-windows --configuration Release -p:Platform=x86 --filter "ProtocolCommandTests|ReusablePipeSessionTests|StreamingCommandTests|ReusablePipeServerTests|VisualTreeSnapshotTests" --no-restore
```

Result: 21 passed, 0 failed.

```powershell
dotnet publish WpfPilot.Cli/WpfPilot.Cli.csproj --configuration Release --no-restore
```

Result: succeeded; `artifacts/WpfPilot.Cli/Release/WpfPilot.Cli.exe` was
produced with `contentFiles/.../WpfPilotResources`.

I also launched `WpfPilot.ExampleApp` and ran the published CLI against it.
`ping`, `tree`, `find`, and `pipe status` succeeded through the real reusable
pipe. The smoke result showed:

- `ping`: ok, root count 1
- `tree`: ok, 108 captured nodes, 4 returned with `--max-depth 3`
- `find --type Button`: ok, 3 matches
- `pipe status`: ok, reusable pipe true, sending false
- target process remained alive

Real CLI checks also exposed failures:

- `click --target-id <button id>` failed with an unhandled target-side error:
  `Missing TargetId property`.
- `screenshot --base64`, `key --keys A`, and `set --target-id ...` also exited
  with unhandled exception output instead of a stable JSON error envelope.
- `stream visual-tree --duration-ms 150 --interval-ms 50` did not exit within
  the command timeout and had to be cleaned up.

## Implementation Match

| Area | Status | Notes |
| --- | --- | --- |
| CLI project, solution wiring, publish artifact | Mostly implemented | `WpfPilot.Cli` and `WpfPilot.Cli.Tests` exist, are in the solution, and publish succeeds with injector resources. |
| JSON envelope and exit codes | Partially implemented | Normal handler success/error paths use `CliResponseEnvelope`; real target-side command failures can still surface as unhandled exception text instead of JSON. |
| Target resolution and `processes` | Mostly implemented | PID/name/window-title resolution exists. Process architecture is often reported as `unknown` for other processes, so metadata is less complete than the examples suggest. |
| Reusable pipe attach | Mostly implemented | Deterministic pipe naming, connect-or-inject, handshake, reusable server, session registry, and non-owning CLI session are present. Real `ping/tree/find/status` reused the target-side listener. |
| `ping` and `pipe status` | Implemented | Handlers and target-side protocol commands exist and work in tests plus real smoke. |
| `tree` | Partially implemented | Flat/nested shape, max depth, limit, props, hidden filtering, paths, and DTO shaping exist. Missing documented options include `--root`, `--include-path`, and special `--props default` / `--props none` handling. |
| `find` | Partially implemented | Type/name/automation/text/property/contains/regex/visible/enabled/limit/require-match work at service level. Repeated `--prop` options are not implemented as documented; filters are semicolon-separated in one option. `--include` only supports path/properties, not children/ancestors. |
| `node` | Partially implemented | Target lookup, ancestors, children, and subtree bool exist. Missing documented `--props` and `--subtree-depth`. |
| `props` and `selectors` | Mostly implemented | Basic target-id flows exist. Selector hints prefer automation ID/name, Name, Uid, text, path, and target ID. |
| `screenshot` | Broken in real CLI path | Handler exists, but the real published CLI failed against ExampleApp because the target-side command did not read the dictionary-shaped CLI command payload. |
| `wait` | Mostly implemented | Polls visual tree snapshots with find-style filters. It is covered by fake-session tests, not a real delayed UI workflow. |
| Action targeting | Not fully implemented | `ElementResolver` supports selectors, first/index, visible/enabled, but the action command-line surface only wires `--target-id` for actions. Find-style action selectors and `--first` / `--index` / `--require-visible` / `--require-enabled` are missing from `CliRootCommand`. |
| `click` | Broken and incomplete | Real CLI `click` failed. There is no documented double-click option, and `--button` accepts `Left`/`Right` rather than the lower-case examples. |
| `focus`, `type`, `key`, `set`, `raise`, `invoke` | Broken or incomplete | Handlers exist, but the same payload-shape problem affects the real path. `type` lacks `--clear-first`; `key` lacks plus-modifier parsing, foreground, and delay options; `set` does not parse JSON scalars; action after-snapshots are not implemented. |
| Safe invoke and routed events | Partially implemented | Target-side allow lists exist for several operations and `Click`/`MouseDoubleClick`, but real CLI invocation is not proven and likely affected by the same command payload issue. |
| Streaming | Broken in real CLI smoke | Unit/fake tests exist, and target-side subscriptions exist. The published CLI did not stop after `--duration-ms 150` in real use. |
| Text output | Minimal | `--format text` prints only `OK <command>` or `ERROR <command> ...`, not the useful text format described in the README. |

## Main Functional Gap

The most serious issue is the command payload shape across the CLI-to-payload
boundary.

`CliAppSession.CreateCommand` creates a `Dictionary<string, object>` and CLI
handlers add values such as `TargetId`, `Format`, `Keys`, and `PropertyName`.
Some newer target-side command processors know how to read dictionaries:

- `AppDriverPayload.GetCommandKind`
- `GetVisualTreeCommand`
- `StartSendingCommand`
- `StopSendingCommand`

But many existing target-side commands still read inputs only through
`PropInfo.GetPropertyValue`, which supports normal CLR properties and
`ExpandoObject`, not `Dictionary<string, object>`. That includes:

- `ScreenshotCommand`
- `ClickCommand`
- `FocusCommand`
- `TypeTextCommand`
- `KeyPressCommand`
- `SetPropertyCommand`
- `KnownRoutedEventCommand`
- `KnownOperationCommand`
- `InvokeCommand`

That explains why tree-based read commands work but screenshot and action
commands fail when run as the real CLI.

## Test Coverage Assessment

The CLI has useful unit coverage, but it is not fully tested against the actual
behavior the design promises.

Strong coverage:

- Command tree existence and shared option binding.
- Response envelope and exit-code mapping.
- Target resolver behavior with fake process snapshots.
- Tree shaping, find filtering, node/props/selectors services.
- Handler behavior with fake `ICliAppSession` implementations.
- Reusable pipe server primitives.
- Some reusable protocol tests against real `WpfPilot.ExampleApp`.

Important gaps:

- No full published-CLI or built-CLI end-to-end test suite that launches
  `WpfPilot.ExampleApp` and invokes `WpfPilot.Cli.exe` as a process.
- Action command tests use fake sessions, so they missed the real
  dictionary/`PropInfo` payload mismatch.
- Screenshot command tests use fake responses, so they missed the real
  `Format` payload mismatch.
- Streaming CLI tests use a fake streaming session, so they missed the real
  duration/stop hang.
- Negative-path tests do not prove stdout remains parseable JSON for
  target-side command errors.
- The documented action selector surface is not tested because it is not wired
  into the CLI command options.

## Does It Match What We Set Out To Build?

Partially.

The implemented code matches the broad architecture: a separate CLI project, a
reusable named pipe, connect-or-inject attach, stable response DTOs, visual tree
snapshot DTOs, and a target-side reusable session. That foundation is real.

The delivered CLI does not yet match the full command contract in `README.md`.
The largest misses are:

- Screenshot and mutating commands are not usable through the real packaged CLI.
- Streaming does not reliably stop as documented.
- Action targeting is target-id only, not selector-based as designed.
- Several documented command options are missing or have different semantics.
- The error contract is not reliable when target-side commands throw.
- Tests do not exercise the final CLI executable across the full agent workflow.

## Recommended Fix Order

1. Fix the CLI payload serialization boundary. Either send typed/anonymous
   command DTOs compatible with existing target commands, or update all
   target-side command readers to handle `IDictionary<string, object>` and
   `JObject` consistently.
2. Add an end-to-end CLI test harness that launches `WpfPilot.ExampleApp`, runs
   the actual CLI executable, parses stdout as JSON, checks stderr, verifies
   target survival, and covers every documented command group.
3. Fix action and screenshot commands against the real reusable pipe, then add
   negative tests for stale targets, invalid keys, unknown events, unknown
   operations, and target-side exceptions.
4. Debug and fix `stream` duration/stop behavior with the real CLI process.
5. Wire action selector options into `CliRootCommand` and action handlers:
   find-style filters, `--first`, `--index`, `--require-visible`, and
   `--require-enabled`.
6. Implement or deliberately remove/adjust the missing documented options:
   `tree --root`, `tree --include-path`, `--props default`, `--props none`,
   `node --props`, `node --subtree-depth`, `type --clear-first`,
   `key --foreground`, `key --delay-ms`, plus key-combo parsing.
7. Implement real `--after target|tree` snapshots or remove the promise from
   the docs. `ActionCommandResult` has fields for this, but handlers currently
   pass `AfterSnapshot = null`.
8. Update `Milestones.md` and the other design docs to mark partial or missing
   items accurately. The current all-checked milestone state does not reflect
   the codebase.

## Bottom Line

The CLI has a solid start and the reusable read-only inspection core is close.
It should not be considered complete. Before this can be called agent-ready, the
real CLI executable needs to pass end-to-end tests for screenshot, actions,
streaming, stable JSON errors, and the documented selector/options surface.
