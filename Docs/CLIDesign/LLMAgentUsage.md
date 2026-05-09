# WpfPilot.Cli Guide for LLM Coding Agents

This guide is for coding agents using `WpfPilot.Cli.exe` to inspect and operate
a WPF app while keeping context usage low.

## Core Rules

- Prefer selectors over `TargetId` for repeatable automation.
- Use short IDs. `--use-short-ids` defaults to `true`, so GUID target IDs are
  shown as 8-character suffixes and can be passed back to `--target-id`.
- Keep JSON compact. Use `--pretty false --hide-empty true` for machine parsing.
- Use text tree output for scanning. Use JSON only when you need structured
  fields.
- Use `config` commands for persistent defaults. Do not edit
  `WpfPilot.Cli.Defaults.json` by hand.
- Do not dump the full tree by default. Filter by type, depth, root, props, and
  limit.
- Write large outputs to local files and search them locally instead of putting
  them into chat.

## Token-Saving Defaults

Prefer command-line flags for one-off calls. Use `config set` only when you will
run the same shape of command repeatedly.

Recommended defaults for agent work:

```powershell
.\WpfPilot.Cli.exe config set common.format json
.\WpfPilot.Cli.exe config set common.pretty false
.\WpfPilot.Cli.exe config set common.hideEmpty true
.\WpfPilot.Cli.exe config set common.useShortIds true
.\WpfPilot.Cli.exe config set commands.tree.limit 300
.\WpfPilot.Cli.exe config set commands.tree.props Name,AutomationProperties.Name,AutomationProperties.AutomationId,Text,Content
.\WpfPilot.Cli.exe config set commands.tree.includePath false
.\WpfPilot.Cli.exe config set commands.tree.includeHidden false
.\WpfPilot.Cli.exe config set commands.find.limit 25
.\WpfPilot.Cli.exe config set commands.find.include properties
```

If you repeatedly target one app, set the process once:

```powershell
.\WpfPilot.Cli.exe config set common.process Sage
```

Clear a repeated target when switching apps:

```powershell
.\WpfPilot.Cli.exe config clear common.process
```

Use `config get` to see only values that differ from built-in defaults:

```powershell
.\WpfPilot.Cli.exe config get --format json --pretty false
.\WpfPilot.Cli.exe config get common.pretty --format json --pretty false
```

Useful config commands:

```powershell
.\WpfPilot.Cli.exe config set commands.tree.typeNames Button,TextBlock,TextBox,MenuItem
.\WpfPilot.Cli.exe config clear commands.tree.typeNames
.\WpfPilot.Cli.exe config reset --yes
```

Use `--json` when setting `null` or a JSON array value:

```powershell
.\WpfPilot.Cli.exe config set commands.tree.typeNames null --json
.\WpfPilot.Cli.exe config set commands.tree.props '["Name","Text","Content"]' --json
```

## Basic Workflow

1. Confirm the target:

```powershell
.\WpfPilot.Cli.exe processes
.\WpfPilot.Cli.exe ping --process Sage
```

`--pid` is the fastest explicit target selector. `--process <name>` is more
readable and now checks the last cached PID for that name before scanning
processes.

2. Get a compact shape of useful controls:

```powershell
.\WpfPilot.Cli.exe tree --process Sage --format text --pretty false --type-names Button,ToggleButton,TextBox,ComboBox,MenuItem,TabItem,ListBoxItem,TreeViewItem,TextBlock --props Name,AutomationProperties.Name,AutomationProperties.AutomationId,Text,Content --limit 200
```

3. Find likely targets directly:

```powershell
.\WpfPilot.Cli.exe find --process Sage --type Button --text Save --include properties --limit 10 --pretty false
.\WpfPilot.Cli.exe find --process Sage --name SaveButton --include properties --limit 10 --pretty false
.\WpfPilot.Cli.exe find --process Sage --automation-id save-action --include properties --limit 10 --pretty false
.\WpfPilot.Cli.exe find --process Sage --contains Content=Save --include properties --limit 10 --pretty false
```

4. Inspect one result:

```powershell
.\WpfPilot.Cli.exe node --process Sage --target-id 016d3b0b --props Name,AutomationProperties.Name,AutomationProperties.AutomationId,Text,Content --children --subtree-depth 1 --pretty false
```

5. Ask for stable selector suggestions:

```powershell
.\WpfPilot.Cli.exe selectors --process Sage --target-id 016d3b0b --pretty false
```

6. Act using the most stable selector available:

```powershell
.\WpfPilot.Cli.exe click --process Sage --automation-id save-action --allow-actions --after target --pretty false
.\WpfPilot.Cli.exe focus --process Sage --name FilterTextBox --allow-actions --pretty false
.\WpfPilot.Cli.exe type --process Sage --name FilterTextBox --text "query" --clear-first --allow-actions --after target --pretty false
```

Use `--target-id <shortId>` only for immediate follow-up work from the current
snapshot. Prefer `--automation-id`, `--name`, or property filters in reusable
scripts.

## Compact Tree Patterns

Use a type filter first:

```powershell
.\WpfPilot.Cli.exe tree --format text --type-names Button,ToggleButton,TextBox,ComboBox,MenuItem,TextBlock --limit 150
```

Use fewer properties:

```powershell
.\WpfPilot.Cli.exe tree --format text --props Name,Text,Content --type-names Button,TextBox,TextBlock --limit 150
```

Use structure only:

```powershell
.\WpfPilot.Cli.exe tree --format text --props none --type-names Button,TextBox,ComboBox --limit 150
```

When a node is interesting, pivot to a subtree:

```powershell
.\WpfPilot.Cli.exe tree --root 016d3b0b --format text --max-depth 3 --props Name,Text,Content --limit 100
```

When output is still large, redirect and search locally:

```powershell
.\WpfPilot.Cli.exe tree --format json --pretty false --limit 1000 > tree.json
Select-String -Path tree.json -Pattern "FilterTextBox|Save|MenuItem"
```

## Choosing JSON vs Text

Use `--format text` for quick visual scans:

```text
- Button targetId=016d3b0b Content="Create Tools Ticket"
  - TextBlock targetId=604d2c0b Text="Create Tools Ticket"
```

Use compact JSON for exact parsing:

```powershell
.\WpfPilot.Cli.exe find --type TextBox --include properties --pretty false
```

Avoid `--pretty` in agent loops unless a human needs to read the output.

## Short ID Behavior

With `useShortIds=true`, the CLI prints GUID target IDs as the last 8
characters:

```text
targetId=016d3b0b
```

You can pass that value back:

```powershell
.\WpfPilot.Cli.exe node --target-id 016d3b0b
```

If the suffix matches more than one GUID, the CLI returns `ambiguous-target`.
Then rerun the discovery command with full IDs:

```powershell
.\WpfPilot.Cli.exe tree --use-short-ids false --format text --type-names Button --limit 50
```

## Screenshots

Screenshots are useful when the tree is not enough, but base64 is expensive.
Prefer writing to a file:

```powershell
.\WpfPilot.Cli.exe screenshot --target-id 016d3b0b --out .\shot.png
```

Only use `--base64` when the consumer specifically needs image bytes in stdout.

## Waiting for UI

Use `wait` after navigation or actions instead of polling the full tree:

```powershell
.\WpfPilot.Cli.exe wait --name SaveButton --visible --enabled --interval-ms 250 --timeout-ms 10000 --pretty false
.\WpfPilot.Cli.exe wait --type TextBlock --text "Done" --match-count 1 --pretty false
```

## Streaming

Streaming emits multiple response envelopes. Use short durations and focused
properties:

```powershell
.\WpfPilot.Cli.exe stream visual-tree --duration-ms 3000 --interval-ms 500 --props Name,Text,Content --pretty false
.\WpfPilot.Cli.exe stream screenshot --target-id 016d3b0b --duration-ms 2000 --interval-ms 500
```

Prefer one-shot `tree`, `find`, `wait`, or `screenshot --out` unless you need to
observe changes over time.

## Action Safety

Mutating commands require `--allow-actions` unless enabled in defaults.

Good pattern:

```powershell
.\WpfPilot.Cli.exe click --automation-id save-action --allow-actions --after target --pretty false
```

Use `--after target` when you need confirmation of the affected element. Use
`--after none` for low-token action loops.

## Recovery Patterns

- `stale-target`: refresh with `find` or `tree`; target IDs are snapshot-scoped.
- `ambiguous-target`: add `--first`, `--index`, stricter selector filters, or
  rerun with `--use-short-ids false`.
- `no-match`: broaden selector filters or inspect a nearby subtree.
- `protocol-error`: run `ping`, then retry. If the target keeps an old payload
  loaded, restart the target app or rebuild/reinject.
- `pipe-failed`: target may be busy, exited, or not injected. Retry `ping`.

## Minimal Agent Loop

```powershell
.\WpfPilot.Cli.exe find --name FilterTextBox --include properties --limit 5 --pretty false
.\WpfPilot.Cli.exe selectors --target-id <id> --pretty false
.\WpfPilot.Cli.exe focus --name FilterTextBox --allow-actions --pretty false
.\WpfPilot.Cli.exe type --name FilterTextBox --text "search text" --clear-first --allow-actions --after target --pretty false
.\WpfPilot.Cli.exe wait --text "search text" --match-count 1 --pretty false
```

That sequence usually costs far fewer tokens than repeatedly dumping a full
visual tree.
