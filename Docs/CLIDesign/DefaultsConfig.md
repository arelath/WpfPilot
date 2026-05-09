# WpfPilot.Cli Defaults Configuration Design

## Goal

Add a JSON defaults file for `WpfPilot.Cli.exe` so users and agents can control
the CLI's normal option defaults without repeating flags on every command.

See [Defaults Config CLI Management](DefaultsConfigCommands.md) for the design
for reading, setting, clearing, and resetting these values from the CLI.

The file is named:

```text
WpfPilot.Cli.Defaults.json
```

The CLI creates it automatically on launch when it does not exist. The generated
file writes every configurable parameter with the same default value the CLI
would use when no command-line argument or config value is supplied.

## File Location

The first implementation should store the file next to the running CLI
executable:

```csharp
Path.Combine(AppContext.BaseDirectory, "WpfPilot.Cli.Defaults.json")
```

That keeps portable/published CLI folders self-contained and makes the behavior
match the way the CLI is currently run from `bin\Release\net8.0-windows`.

If the directory is not writable, the CLI should return `invalid-config` before
running a command. For `--help` and no-argument help, write the warning to stderr
and still show help.

## Precedence

Defaults are resolved in this order:

1. Command-line option value.
2. `WpfPilot.Cli.Defaults.json` value.
3. Built-in CLI default.

Missing properties are treated as "use the built-in default". Explicit `null`
is accepted only for nullable options and means the same thing as the generated
unset default.

Existing files should be self-healed on load. If a known property is missing,
the CLI should add that property with its built-in default without overwriting
any existing user value.

## Startup Flow

`Program.Main` should load defaults before creating the command tree:

1. Resolve the defaults path from `AppContext.BaseDirectory`.
2. Create the file with the complete built-in defaults document if it is
   missing.
3. Read and validate the JSON document.
4. Add any missing known properties with built-in defaults.
5. Create the `CliRootCommand` with the loaded defaults.
6. Parse arguments and invoke as today.

File creation should use `FileMode.CreateNew` so two CLI launches racing at
startup do not corrupt the file. If another process creates the file first, read
the existing file and continue.

## Command-Line Boolean Overrides

The config file can set boolean defaults to `true`, so the command line needs a
way to turn them back off for a single run. Boolean options should support
explicit values while preserving the existing flag behavior:

```powershell
WpfPilot.Cli.exe tree --pretty
WpfPilot.Cli.exe tree --pretty false
WpfPilot.Cli.exe tree --hide-empty false
WpfPilot.Cli.exe key --foreground false
```

The first form means `true`, matching current behavior. The explicit `false`
form is needed for complete command-line-over-config precedence.

## Generated Default File

The generated JSON should be indented, stable in property order, and contain no
comments because it must remain valid JSON.

List-like command-line options such as `--props` and `--include` are represented
as JSON arrays. The command-line surface remains comma-separated text.

```json
{
  "schemaVersion": 1,
  "common": {
    "pid": null,
    "process": null,
    "windowTitle": null,
    "timeoutMs": 10000,
    "format": "json",
    "pretty": false,
    "hideEmpty": true,
    "useShortIds": true,
    "debug": false,
    "noInject": false,
    "pipeId": null,
    "allowActions": false,
    "allowArbitraryInvoke": false,
    "after": "none"
  },
  "commands": {
    "processes": {
      "name": null,
      "showAll": false
    },
    "tree": {
      "shape": "flat",
      "root": null,
      "maxDepth": -1,
      "limit": 1000,
      "props": [
        "Name",
        "AutomationProperties.Name",
        "AutomationProperties.AutomationId",
        "Text",
        "Content",
        "IsVisible",
        "IsEnabled"
      ],
      "typeNames": null,
      "includePath": false,
      "includeHidden": false
    },
    "find": {
      "type": null,
      "typeContains": null,
      "name": null,
      "automationId": null,
      "text": null,
      "propertyEquals": null,
      "propertyContains": null,
      "propertyRegex": null,
      "visible": false,
      "enabled": false,
      "caseSensitive": false,
      "limit": 50,
      "include": [
        "path",
        "properties"
      ],
      "requireMatch": false
    },
    "node": {
      "targetId": null,
      "props": "default",
      "ancestors": false,
      "children": false,
      "subtree": false,
      "subtreeDepth": null
    },
    "props": {
      "targetId": null,
      "props": [
        "Name",
        "AutomationProperties.Name",
        "AutomationProperties.AutomationId",
        "Text",
        "Content",
        "IsVisible",
        "IsEnabled"
      ]
    },
    "selectors": {
      "targetId": null
    },
    "screenshot": {
      "targetId": null,
      "imageFormat": "png",
      "outputPath": null,
      "base64": false
    },
    "wait": {
      "type": null,
      "typeContains": null,
      "name": null,
      "automationId": null,
      "text": null,
      "propertyEquals": null,
      "propertyContains": null,
      "propertyRegex": null,
      "visible": false,
      "enabled": false,
      "caseSensitive": false,
      "intervalMs": 250,
      "matchCount": 1,
      "requireMatch": false
    },
    "stream": {
      "durationMs": 0,
      "intervalMs": 1000,
      "props": [
        "Name",
        "AutomationProperties.Name",
        "AutomationProperties.AutomationId",
        "Text",
        "Content",
        "IsVisible",
        "IsEnabled"
      ],
      "targetId": null,
      "imageFormat": "png"
    },
    "click": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "text": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      },
      "button": "Left",
      "double": false
    },
    "focus": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "text": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      }
    },
    "type": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      },
      "text": null,
      "clearFirst": false
    },
    "key": {
      "keys": null,
      "foreground": true,
      "delayMs": 50
    },
    "set": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "text": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      },
      "property": null,
      "value": null
    },
    "raise": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "text": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      },
      "event": null
    },
    "invoke": {
      "selector": {
        "targetId": null,
        "type": null,
        "typeContains": null,
        "name": null,
        "automationId": null,
        "text": null,
        "propertyEquals": null,
        "propertyContains": null,
        "propertyRegex": null,
        "caseSensitive": false,
        "first": false,
        "index": null,
        "requireVisible": false,
        "requireEnabled": false
      },
      "operation": null,
      "code": null
    },
    "pipe": {
      "status": {}
    }
  }
}
```

## Name Mapping

Most JSON property names are the command-line option names converted to
camelCase. The intentional differences are:

- `propertyEquals` maps to `--prop`.
- `propertyContains` maps to `--contains`.
- `propertyRegex` maps to `--regex`.
- `outputPath` maps to `--out`.
- `props` remains `props` because it mirrors `--props`.

## Validation Rules

Validation should happen before target resolution or injection.

- `schemaVersion` must be `1`.
- `format` must be `json` or `text`.
- `hideEmpty` controls whether JSON output removes null values, empty strings,
  empty arrays, and empty objects.
- `useShortIds` controls whether GUID `TargetId` values are displayed as their
  last 8 characters and whether 8-character target IDs are resolved back to the
  full target-side GUID before commands are sent.
- `after` must be `none`, `target`, or `tree`.
- `tree.shape` must be `flat` or `nested`.
- `tree.typeNames` may be `null` or an array of exact WPF type names to include
  in tree output.
- `imageFormat` values must be `png`, `jpg`, `jpeg`, `bmp`, or `gif`.
- `click.button` must be `left`, `right`, `Left`, or `Right`.
- Durations, intervals, delays, limits, and match counts must be integers.
- Nullable strings and nullable integers may be `null`.
- List properties must be arrays of non-empty strings.

Malformed JSON, invalid types, or invalid enum values should return
`invalid-config`. Unknown properties should be left alone when self-healing so
the file can safely carry future settings.

## Implementation Shape

Add a small configuration layer under `WpfPilot.Cli`, for example:

```text
Configuration/
  CliDefaults.cs
  CliDefaultsStore.cs
  CliDefaultsValidation.cs
```

Responsibilities:

- `CliDefaults` is the typed model for built-in and loaded defaults.
- `CliDefaultsStore` resolves the path, creates the missing file, reads JSON,
  and writes missing default properties.
- `CliDefaultsValidation` validates enum values and numeric types before the
  command tree is built.

`CliRootCommand.Create()` should become:

```csharp
CliRootCommand.Create(CliDefaults defaults)
```

Each option's `DefaultValueFactory` should use the loaded defaults. Handlers can
continue using `parseResult.GetValue(...)`.

For list-backed options, convert JSON arrays into the comma-separated strings
the existing handlers already parse:

```csharp
string.Join(",", defaults.Commands.Tree.Props)
```

## Security Defaults

The generated file should keep risky behavior disabled:

- `allowActions`: `false`
- `allowArbitraryInvoke`: `false`
- `noInject`: `false`

Users may still opt into these values through the defaults file, but the file
should be treated as local executable-adjacent configuration. It should not be
loaded from the target application's directory or from arbitrary working
directories.

## Tests

Add tests around the configuration layer and CLI startup:

- Missing config file is created with all known options and defaults.
- No-argument launch still displays help and creates the config file.
- Existing config values are not overwritten.
- Missing known properties are added with built-in defaults.
- Malformed JSON returns `invalid-config`.
- Invalid enum values return `invalid-config`.
- `common.pretty = true` changes JSON output formatting without `--pretty`.
- A command-line boolean explicit `false` overrides a config default of `true`.
- Command-specific defaults apply, such as `stream.intervalMs`,
  `tree.props`, `tree.typeNames`, `find.include`, and `key.foreground`.
- Command-line values override command-specific config defaults.
- `common.hideEmpty = true` removes null values, empty strings, empty arrays,
  and empty objects from JSON output by default.
- `--hide-empty false` keeps null and empty JSON properties for diagnostics.
- `common.useShortIds = true` shortens GUID target IDs in JSON/text output and
  accepts 8-character target ID suffixes for targeted commands.
- `--use-short-ids false` keeps full GUID target IDs in output and requires full
  IDs for lookup.
- The generated file snapshot contains every option currently registered in
  `CliRootCommand`.

Most tests can avoid real WPF targets by validating command parsing and output
formatting against commands such as `processes`, parse-only helpers, or isolated
configuration services.
