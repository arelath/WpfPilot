# Defaults Config CLI Management Design

## Goal

Add CLI commands for reading, setting, and clearing values in
`WpfPilot.Cli.Defaults.json` without requiring users or agents to edit the JSON
file by hand.

The management commands should be safe for automation:

- They must not require a target process.
- They must not inject into an application.
- They must use the same stable JSON envelope as other CLI commands.
- They must validate values before writing the defaults file.
- They must preserve unknown future properties already present in the file.

## Command Surface

Add a top-level `config` command with these subcommands:

```powershell
WpfPilot.Cli.exe config get [path]
WpfPilot.Cli.exe config set <path> <value> [--json]
WpfPilot.Cli.exe config clear <path>
WpfPilot.Cli.exe config reset --yes
```

`get` reads the whole config when no path is supplied, or one value when a path
is supplied. Whole-config output excludes unset values so optional `null`
properties and now-empty containers do not clutter the response.

`set` writes a new value for one known config path.

`clear` resets one known config path to its built-in default. It should not
delete the property from the file because normal config loading self-heals
missing known properties back into the document.

`reset --yes` rewrites the whole file to the built-in defaults document. This is
the recovery path when the file is malformed enough that `get`, `set`, or
`clear` cannot safely edit it.

Examples:

```powershell
WpfPilot.Cli.exe config get
WpfPilot.Cli.exe config get common.pretty
WpfPilot.Cli.exe config get commands.tree
WpfPilot.Cli.exe config set common.pretty true
WpfPilot.Cli.exe config set common.hideEmpty true
WpfPilot.Cli.exe config set commands.tree.limit 200
WpfPilot.Cli.exe config set commands.tree.typeNames Button,TextBlock,TextBox,MenuItem
WpfPilot.Cli.exe config set commands.tree.typeNames '["Button","TextBlock"]' --json
WpfPilot.Cli.exe config clear commands.tree.typeNames
WpfPilot.Cli.exe config reset --yes
```

## Path Syntax

Paths use dot-separated JSON property names from the defaults file:

```text
common.pretty
common.hideEmpty
common.useShortIds
commands.tree.props
commands.tree.typeNames
commands.click.selector.requireVisible
commands.key.foreground
```

The first implementation should require exact camelCase JSON names. It should
not support arbitrary JSONPath, wildcards, filters, or array indexes.

`get` may read object paths such as `commands.tree`. `set` and `clear` should
only operate on known leaf paths. Setting entire objects is too easy to get
wrong and makes validation errors harder to explain.

`schemaVersion` is read-only. `config get schemaVersion` is allowed, but
`config set schemaVersion ...` and `config clear schemaVersion` should return
`invalid-config-path`.

Unknown paths should return `invalid-config-path` rather than silently creating
new settings. Unknown properties already present in the JSON file should still
be preserved when a known path is edited.

## Value Parsing

`config set` should infer the expected type from the built-in defaults model and
the existing `CliDefaults` type. Values are parsed before any file write.

Rules:

- Boolean paths accept `true` or `false`, case-insensitive.
- Integer paths accept invariant-culture integers.
- String paths accept the supplied text exactly.
- Nullable string and nullable integer paths accept `null` only with `--json`,
  or through `config clear`.
- String-list paths accept comma-separated text by default.
- With `--json`, values are parsed as JSON literals.

Examples:

```powershell
WpfPilot.Cli.exe config set common.pretty true
WpfPilot.Cli.exe config set commands.tree.limit 100
WpfPilot.Cli.exe config set common.process Sage
WpfPilot.Cli.exe config set commands.tree.typeNames Button,TextBlock
WpfPilot.Cli.exe config set commands.tree.typeNames null --json
WpfPilot.Cli.exe config set commands.tree.props '["Name","Text","Content"]' --json
```

For string-list paths, comma-separated values should trim whitespace and reject
empty entries:

```text
Button, TextBlock, TextBox -> ["Button", "TextBlock", "TextBox"]
Button,,TextBlock          -> invalid-config-value
```

For enum-like string paths, reuse the existing validation rules from
`CliDefaultsValidation`. For example, `common.format` must still be `json` or
`text`, and `commands.tree.shape` must still be `flat` or `nested`.

## Clear Semantics

`clear` means "restore this setting to the built-in default."

Examples:

```powershell
WpfPilot.Cli.exe config clear common.pretty
WpfPilot.Cli.exe config clear commands.tree.typeNames
WpfPilot.Cli.exe config clear common.process
```

If the built-in default is `null`, the resulting JSON value is `null`. If the
built-in default is a non-null scalar or array, that value is written back.

This keeps the generated defaults file complete and stable. It also avoids a
confusing delete-and-self-heal cycle where clearing a property removes it only
for the next CLI launch to add it back.

## Output Shape

Config commands should use the normal response envelope and should not include a
target.

`config get` with no path returns a pruned view of the defaults document:

```json
{
  "ok": true,
  "command": "config get",
  "timestampUtc": "2026-05-09T12:00:00.0000000Z",
  "data": {
    "defaultsPath": "D:\\dev\\research\\WpfPilot2\\bin\\Release\\net8.0-windows\\WpfPilot.Cli.Defaults.json",
    "values": {
      "schemaVersion": 1,
      "common": {
        "timeoutMs": 10000,
        "format": "json",
        "pretty": false,
        "hideEmpty": true,
        "useShortIds": true,
        "debug": false,
        "noInject": false,
        "allowActions": false,
        "allowArbitraryInvoke": false,
        "after": "none"
      }
    }
  },
  "diagnostics": []
}
```

The pruned view removes `null`, empty strings, empty arrays, and empty objects.
It does not remove meaningful scalar values such as `false`, `0`, or `-1`.

`config get common.pretty`:

```json
{
  "ok": true,
  "command": "config get",
  "timestampUtc": "2026-05-09T12:00:00.0000000Z",
  "data": {
    "path": "common.pretty",
    "value": false,
    "defaultsPath": "D:\\dev\\research\\WpfPilot2\\bin\\Release\\net8.0-windows\\WpfPilot.Cli.Defaults.json"
  },
  "diagnostics": []
}
```

`config set common.pretty true`:

```json
{
  "ok": true,
  "command": "config set",
  "timestampUtc": "2026-05-09T12:00:00.0000000Z",
  "data": {
    "path": "common.pretty",
    "previousValue": false,
    "value": true,
    "changed": true,
    "defaultsPath": "D:\\dev\\research\\WpfPilot2\\bin\\Release\\net8.0-windows\\WpfPilot.Cli.Defaults.json"
  },
  "diagnostics": []
}
```

`config clear commands.tree.typeNames`:

```json
{
  "ok": true,
  "command": "config clear",
  "timestampUtc": "2026-05-09T12:00:00.0000000Z",
  "data": {
    "path": "commands.tree.typeNames",
    "previousValue": ["Button", "TextBlock"],
    "value": null,
    "changed": true,
    "defaultsPath": "D:\\dev\\research\\WpfPilot2\\bin\\Release\\net8.0-windows\\WpfPilot.Cli.Defaults.json"
  },
  "diagnostics": []
}
```

`--format text` can use compact human-readable output:

```text
common.pretty=false
set common.pretty=true
cleared commands.tree.typeNames=null
```

Agents should prefer JSON.

## Startup Flow

The current `Program.Run` loads `WpfPilot.Cli.Defaults.json` before creating the
command tree. That is right for normal commands, but config commands need a
bootstrap path so users can inspect or repair config state.

Recommended flow:

1. `config get`, `config set`, and `config clear` keep the normal
   load-before-parse behavior so output defaults such as `common.pretty`,
   `common.hideEmpty`, and `common.format` are honored.
2. `config reset --yes` creates the command tree with built-in defaults and
   passes `defaultsPath` to `ConfigCommandHandler` without first loading the
   existing file.
3. `config get`, `config set`, and `config clear` call the config editor, which
   creates the file if missing, reads it, self-heals missing known properties,
   validates it, and then performs the requested operation.
4. `config reset --yes` rewrites the file from built-in defaults without first
   requiring the existing file to deserialize.

This lets `config reset --yes` work even when the defaults file is malformed.

## Implementation Shape

Add a config command handler and small editing layer:

```text
WpfPilot.Cli/
  Commands/
    ConfigCommandHandler.cs
  Configuration/
    CliDefaultsEditor.cs
    CliDefaultsPath.cs
    CliDefaultsValueParser.cs
```

Suggested responsibilities:

- `ConfigCommandHandler`: parses command options, writes response envelopes, and
  never resolves a target process.
- `CliDefaultsEditor`: reads `JsonObject`, finds known paths, edits values,
  validates the full document, and writes atomically.
- `CliDefaultsPath`: resolves dot paths against built-in defaults and returns
  metadata such as expected type, nullability, and read-only status.
- `CliDefaultsValueParser`: converts command-line text or JSON literals into
  typed `JsonNode` values.

`CliDefaultsStore` should expose internal helpers for editor use:

```csharp
internal static JsonObject LoadOrCreateDocument(string path);
internal static JsonObject CreateBuiltInDocument();
internal static void ValidateDocument(JsonObject document);
internal static void WriteAtomic(string path, JsonObject document);
internal static void Reset(string path);
```

`WriteAtomic` should write a temporary file in the same directory and then
replace or move it into place. This avoids partially written defaults files if
the process is interrupted.

## Validation And Errors

The editor should validate the entire document after each proposed edit and
before writing.

Recommended error codes:

- `invalid-config`: malformed JSON, unreadable file, unwritable file, or full
  document validation failure.
- `invalid-config-path`: unknown path, object path passed to `set` or `clear`,
  read-only path, or array index syntax.
- `invalid-config-value`: value cannot be parsed as the expected type or fails
  known validation rules.
- `invalid-arguments`: missing path, missing value, `reset` without `--yes`, or
  invalid command usage.

Failed edits must leave the existing file unchanged.

## Tests

Add tests to `WpfPilot.Cli.Tests`:

- `config get` creates a missing file and returns the pruned current document.
- `config get` excludes unset `null` values and empty containers from the
  whole-config response, even when `--hide-empty false` is used.
- `config get common.pretty` returns one scalar value.
- `config get commands.tree` returns an object.
- `config set common.pretty true` writes a boolean and reports previous value.
- `config set commands.tree.limit 200` writes an integer.
- `config set commands.tree.typeNames Button,TextBlock` writes a string array.
- `config set commands.tree.typeNames null --json` writes `null`.
- `config clear common.pretty` restores `false`.
- `config clear commands.tree.typeNames` restores `null`.
- `config reset --yes` rewrites the full built-in defaults document.
- Unknown paths return `invalid-config-path`.
- Object paths passed to `set` or `clear` return `invalid-config-path`.
- Bad values return `invalid-config-value` and do not change the file.
- Invalid enum-like values fail through `CliDefaultsValidation`.
- Unknown future properties in the file are preserved after editing a known
  value.
- Config commands do not require `--pid`, `--process`, or `--window-title`.
- Config commands do not invoke `TargetResolver`, do not create a
  `CliAppSession`, and do not inject into a target.
- Normal commands still load defaults exactly as they do today.
