# Drag and Drop Support Design

## Goal

Add drag and drop support to the WpfPilot testing framework first, then expose
the same capability through the CLI. The primary implementation should let
normal WpfPilot tests move UI items between WPF controls with the public
`Element` API, while the CLI later reuses the same target-side payload command.

The feature should support common real-app workflows:

- Drag a list/tree/grid item onto another control.
- Reorder items inside a list-like control.
- Drop onto a tab, canvas, editor, asset browser, or tree node.
- Verify the result through normal test assertions.
- Verify the result with `--after target` or `--after tree`.

## Non-Goals

- Cross-process drag and drop in the first implementation.
- Dragging files from Explorer into the target app in the first implementation.
- Full arbitrary `IDataObject` construction by default.
- Background/offscreen dragging. The first-class path should assume the target
  window is visible and can receive real pointer input.

## Why Drag Is Different From Click

`ClickCommand` currently raises trusted WPF mouse down/up events inside the
target process. That works for many click handlers, but drag/drop commonly
depends on real mouse coordinates, capture state, thresholds, and application
code that starts `DragDrop.DoDragDrop` during `MouseMove`.

`AppHooks` already notes that WPF mouse coordinates cannot be faked reliably.
For drag/drop, the most reliable default should be a real OS pointer gesture:

1. Resolve source and destination elements in the visual tree.
2. Compute screen coordinates inside the target process.
3. Bring the target window to the foreground.
4. Use Win32 `SendInput` to move/down/move/up the mouse.
5. Let the app's normal drag source and drop target logic run.

A direct WPF routed-event mode can be added later for targeted tests of drop
handlers, but it should not be the default because it bypasses source-side drag
creation logic.

## Testing Framework First

The first implementation should add a public test-facing API on `Element`.
This keeps the behavior aligned with the existing WpfPilot model where tests
call `Click`, `Type`, `Select`, `Expand`, `SetProperty`, and then assert against
the app state.

Recommended public shape:

```csharp
var source = appDriver.GetElement(x => x["Name"] == "DragSourceItemA");
var destination = appDriver.GetElement(x => x["Name"] == "DropTargetPanel");

source.DragTo(destination);

appDriver.GetElement(x => x["Name"] == "DragDropStatus")
    .Assert(x => x["Text"] == "Dropped DragSourceItemA on DropTargetPanel");
```

Additional overloads can cover non-center drag points without making the common
case noisy:

```csharp
source.DragTo(destination, new DragOptions
{
    FromPoint = DragPoint.Center,
    ToPoint = DragPoint.Center,
    DurationMs = 500,
    Steps = 12,
    HoldMs = 150,
    SettleMs = 100,
});

source.DragTo(destination, fromPoint: "20,10", toPoint: "center");
```

Suggested option types:

```csharp
public sealed class DragOptions
{
    public DragPoint FromPoint { get; init; } = DragPoint.Center;
    public DragPoint ToPoint { get; init; } = DragPoint.Center;
    public MouseButton Button { get; init; } = MouseButton.Left;
    public int DurationMs { get; init; } = 500;
    public int Steps { get; init; } = 12;
    public int HoldMs { get; init; } = 150;
    public int SettleMs { get; init; } = 100;
    public bool Foreground { get; init; } = true;
}

public readonly record struct DragPoint(string Value)
{
    public static DragPoint Center { get; } = new("center");
    public static DragPoint At(double x, double y) => new($"{x},{y}");
}
```

`Element.DragTo` should follow the existing `Element.Click` pattern:

1. Refresh stale source and destination elements before sending the command.
2. Send `DragDropCommand` through the existing named pipe channel.
3. Include both full target IDs in the payload.
4. Retry once when the response identifies a stale source or destination.
5. Call `AppDriver.OnAction()` so cached visual tree elements are invalidated.
6. Return the source element for fluent chaining.

Example command payload sent by the testing framework:

```csharp
Channel.GetResponse(new
{
    Kind = nameof(DragDropCommand),
    SourceTargetId = TargetId,
    DestinationTargetId = destination.TargetId,
    FromPoint = options.FromPoint.Value,
    ToPoint = options.ToPoint.Value,
    Button = options.Button.ToString(),
    DurationMs = options.DurationMs,
    Steps = options.Steps,
    HoldMs = options.HoldMs,
    SettleMs = options.SettleMs,
    Foreground = options.Foreground,
});
```

The existing single-target stale retry helper is not enough by itself because a
drag has two target IDs. The framework should either add a two-target retry
helper or handle these cases inside `DragTo`:

- `StaleSourceElement`: refresh the source element, keep the destination, retry.
- `StaleDestinationElement`: refresh the destination element, keep the source,
  retry.
- Both stale: refresh both once, retry once, then throw if still stale.

## How This Works Through Tests

Drag/drop should be proven through four test layers before the CLI command is
added.

### Pure Unit Tests

These tests should not move the real mouse or require `WpfPilot.ExampleApp`.
They keep parsing and input sequencing deterministic.

Add tests for:

- `DragPointParserTests`: parses `center`, `x,y`, whitespace, and rejects bad
  values.
- `DragOptionsTests`: validates defaults, supported buttons, timing values, and
  `steps` bounds.
- `MouseInputTests`: verifies a drag emits `move`, `down`, intermediate moves,
  wait points, and `up` in order behind an injectable platform abstraction.
- `DragDropCommandTests`: validates command payload reading through
  `CommandValueReader`, including missing IDs and malformed points.

`MouseInputTests` should use an interface such as:

```csharp
internal interface IMouseInputPlatform
{
    void MoveTo(int x, int y);
    void MouseDown(MouseButton button);
    void MouseUp(MouseButton button);
}
```

The production implementation uses Win32 `SendInput`. Unit tests use a fake
platform that records calls, so test runs do not disturb the desktop pointer.

### Payload Protocol Tests

`WpfPilot.Tests/ProtocolCommandTests.cs` should send `DragDropCommand` directly
to the injected payload, the same way existing protocol tests exercise
`ClickCommand`, `FocusCommand`, `TypeTextCommand`, `KeyPressCommand`,
`SetPropertyCommand`, `KnownRoutedEventCommand`, and `KnownOperationCommand`.

The protocol test should:

1. Launch `WpfPilot.ExampleApp`.
2. Resolve a draggable source element and a drop target from the visual tree.
3. Send `DragDropCommand` with explicit IDs and gesture options.
4. Verify the payload returns success.
5. Fetch the status element or target area and verify the drop changed app
   state.

Example payload:

```csharp
AssertSuccess(SendCommand(process, options, CreateCommand(nameof(DragDropCommand),
    timeoutMs: 5_000,
    extra: new Dictionary<string, object>
    {
        ["SourceTargetId"] = sourceId,
        ["DestinationTargetId"] = destinationId,
        ["FromPoint"] = "center",
        ["ToPoint"] = "center",
        ["Button"] = "Left",
        ["DurationMs"] = 300,
        ["Steps"] = 8,
        ["HoldMs"] = 100,
        ["SettleMs"] = 100,
        ["Foreground"] = true,
    })));
```

Also add negative protocol tests for missing source, missing destination,
non-`UIElement` targets, hidden targets, malformed points, and stale target IDs.

### Public Framework Integration Tests

`WpfPilot.Tests/ElementTests.cs` should cover the real public API:

```csharp
[Test]
public void DragToDropsItemOnTarget()
{
    var source = appDriver.GetElement(x => x["Name"] == "DragSourceItemA");
    var destination = appDriver.GetElement(x => x["Name"] == "DropTargetPanel");

    source.DragTo(destination);

    appDriver.GetElement(x => x["Name"] == "DragDropStatus")
        .Assert(x => x["Text"] == "Dropped DragSourceItemA on DropTargetPanel");
}
```

Add one test that uses non-default options so the API is not only tested through
defaults:

```csharp
source.DragTo(destination, new DragOptions
{
    FromPoint = DragPoint.At(10, 10),
    ToPoint = DragPoint.Center,
    DurationMs = 250,
    Steps = 6,
});
```

Add stale-element coverage once the two-target retry path exists. The test can
capture source and destination elements, mutate the example app so one control
is recreated, then verify `DragTo` either refreshes and succeeds or throws the
same style of stale-element error as the rest of `Element`.

### Real Input Test Handling

Gesture-mode integration tests send real mouse input. They should be isolated:

- Put them in a `RealInput` or equivalent test category.
- Avoid running them in parallel with other desktop-input tests.
- Ensure the example app is foreground before the gesture starts.
- Use fixed-size controls and no animations so coordinates are stable.
- Keep durations short but above the drag threshold, such as `250..500 ms`.
- Assert semantic app state after the drop, not just command success.

The example app should get a small deterministic drag/drop surface:

- A visible source item named `DragSourceItemA`.
- A visible target named `DropTargetPanel` with `AllowDrop=true`.
- A visible status text element named `DragDropStatus`.
- Standard WPF handlers that call `DragDrop.DoDragDrop` from source mouse move
  and update status on `Drop`.

## Proposed CLI Surface

After the framework and payload command are working, add a CLI mutating command:

```powershell
WpfPilot.Cli.exe drag --target-id <sourceId> --to-target-id <destId> --allow-actions
```

Source selector options reuse the existing action selector set:

```text
--target-id <id>
--type <type>
--type-contains <text>
--name <text>
--automation-id <id>
--text <text>
--prop <name=value;...>
--contains <name=value;...>
--regex <name=pattern;...>
--case-sensitive
--first
--index <n>
--require-visible
--require-enabled
```

Destination selector options use a `--to-` prefix:

```text
--to-target-id <id>
--to-type <type>
--to-type-contains <text>
--to-name <text>
--to-automation-id <id>
--to-text <text>
--to-prop <name=value;...>
--to-contains <name=value;...>
--to-regex <name=pattern;...>
--to-case-sensitive
--to-first
--to-index <n>
--to-require-visible
--to-require-enabled
```

Gesture options:

```text
--from-point center|x,y     Source element point. Default: center.
--to-point center|x,y       Destination element point. Default: center.
--button left|right         Default: left.
--duration-ms <int>         Mouse-down-to-mouse-up duration. Default: 500.
--steps <int>               Number of move steps. Default: 12.
--hold-ms <int>             Pause after mouse down. Default: 150.
--settle-ms <int>           Pause before mouse up. Default: 100.
--foreground                Bring target window to foreground. Default: true.
--mode gesture|routed       Default: gesture.
--after none|target|tree    Existing common action snapshot option.
```

Examples:

```powershell
WpfPilot.Cli.exe drag --process Sage --target-id a1b2c3d4 --to-target-id e5f6a7b8 --allow-actions --after tree

WpfPilot.Cli.exe drag --process Sage --type ListBoxItem --text "Clip A" --to-name Timeline --allow-actions

WpfPilot.Cli.exe drag --process Sage --name AssetRow --to-type TreeViewItem --to-text "Folder" --from-point 20,10 --to-point center --allow-actions
```

## Defaults Config

Add command defaults:

```json
{
  "commands": {
    "drag": {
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
        "requireVisible": true,
        "requireEnabled": true
      },
      "destination": {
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
        "requireVisible": true,
        "requireEnabled": true
      },
      "fromPoint": "center",
      "toPoint": "center",
      "button": "left",
      "durationMs": 500,
      "steps": 12,
      "holdMs": 150,
      "settleMs": 100,
      "foreground": true,
      "mode": "gesture"
    }
  }
}
```

## Command Handler Design

Add `DragCommandHandler` in `WpfPilot.Cli/Commands`.

Responsibilities:

- Enforce `ActionGate` with `--allow-actions`.
- Resolve the source element using existing `ActionCommandSupport`.
- Resolve the destination element using a new prefixed selector options record.
- Honor short IDs through `ElementResolver`.
- Validate timing and point options.
- Send `DragDropCommand` to the target payload with full source/destination IDs.
- Return an `ActionCommandResult`-style response with both resolved elements.
- Support `--after target` by returning the destination node, because that is
  usually the element whose state changes after a drop.
- Support `--after tree` through the existing tree snapshot path.

Potential response data:

```json
{
  "action": "drag",
  "resolvedTarget": { "targetId": "a1b2c3d4", "typeName": "ListBoxItem" },
  "resolvedDestination": { "targetId": "e5f6a7b8", "typeName": "TreeViewItem" },
  "result": {
    "success": true,
    "mode": "gesture",
    "fromScreen": { "x": 1210, "y": 442 },
    "toScreen": { "x": 1560, "y": 615 },
    "steps": 12
  },
  "after": "tree",
  "afterSnapshot": {}
}
```

## Target Payload Design

Add `DragDropCommand` under `WpfPilot/AppDriverPayload/Commands`.

Input payload:

```json
{
  "Kind": "DragDropCommand",
  "SourceTargetId": "<full-guid>",
  "DestinationTargetId": "<full-guid>",
  "FromPoint": "center",
  "ToPoint": "center",
  "Button": "Left",
  "DurationMs": 500,
  "Steps": 12,
  "HoldMs": 150,
  "SettleMs": 100,
  "Foreground": true,
  "Mode": "gesture",
  "TimeoutMs": 10000
}
```

Processing steps for `gesture` mode:

1. Parse and validate source/destination GUIDs.
2. Resolve both targets from `TreeItem.GetTarget`.
3. Require both targets to be `UIElement`.
4. Require both elements to be visible and have non-empty render bounds.
5. Compute element-relative points:
   - `center`: `new Point(ActualWidth / 2, ActualHeight / 2)`
   - `x,y`: element-relative device-independent pixels.
6. Convert points with `uiElement.PointToScreen(point)`.
7. Optionally foreground the containing window.
8. Move mouse to source point.
9. Send mouse down.
10. Wait `holdMs`.
11. Move to destination in `steps` linear or eased increments.
12. Wait `settleMs`.
13. Send mouse up.
14. Return success and the computed points.

The implementation should use a new helper, for example:

```text
WpfPilot/AppDriverPayload/MouseInput.cs
```

`MouseInput` should wrap `SendInput` and expose:

```csharp
MoveTo(Point screenPoint)
MouseDown(MouseButton button)
MouseUp(MouseButton button)
Drag(Point from, Point to, MouseButton button, int durationMs, int steps, int holdMs, int settleMs)
```

Use absolute screen coordinates for `SendInput`. Avoid depending on WPF mouse
state patches for the physical path.

## Optional Routed Mode

`--mode routed` can be a later phase for targeted drop-handler testing.

Routed mode would:

- Build a `DataObject`.
- Raise `PreviewDragEnter`, `DragEnter`, `PreviewDragOver`, `DragOver`,
  `PreviewDrop`, and `Drop` on the destination.
- Optionally raise source-side `PreviewMouseDown`, `MouseDown`,
  `PreviewMouseMove`, `MouseMove`, `QueryContinueDrag`, and `GiveFeedback`.

Proposed future data options:

```text
--data-text <text>
--data-file <path>
--data-format <name>
--data-json <json>
--effects copy|move|link
```

Routed mode should be considered less representative than `gesture` mode unless
the caller knows the destination accepts the supplied data format.

## Safety

`Element.DragTo` is intentionally a mutating test action. The later CLI `drag`
command is also mutating and must require `--allow-actions` by default.

Additional safeguards:

- Reject when source or destination cannot be resolved exactly.
- Reject hidden or disabled source/destination by default.
- Reject negative timing values.
- Clamp `steps` to a practical range, such as `1..200`.
- Clamp `durationMs`, `holdMs`, and `settleMs` to avoid accidental long hangs.
- Return `stale-target` if either element is missing.
- Return `unsupported-target` if either element is not a `UIElement`.
- Return `invalid-arguments` for bad points or unsupported mode.

## Testing Plan

The primary test plan is the framework-first plan in
[How This Works Through Tests](#how-this-works-through-tests). Those tests must
pass before the CLI surface is implemented.

After the framework API and payload command are covered, add CLI-specific tests:

- Command parsing for all source and destination selector options.
- Defaults config creation and validation for `commands.drag`.
- `DragCommandHandler` sends `DragDropCommand` with full resolved IDs.
- Short source and destination IDs resolve correctly.
- Missing destination selector returns `invalid-arguments`.
- Ambiguous source or destination returns `ambiguous-target`.
- Invalid point strings return `invalid-arguments`.
- `--after target` returns destination snapshot.
- Real CLI drag against `WpfPilot.ExampleApp` using short IDs.
- Real CLI drag using source and destination selectors.
- Real CLI drag with `--after target`.
- Real CLI drag failure for stale IDs.

## Implementation Phases

### Phase 1: Framework Gesture MVP

- Add public `Element.DragTo` overloads and `DragOptions`.
- Add two-target stale-element retry behavior.
- Add target-side `DragDropCommand` shared by framework and CLI.
- Add `MouseInput` using `SendInput`.
- Add example app drag/drop surface.
- Add pure unit, payload protocol, and public framework integration tests.

### Phase 2: CLI Surface

- Add CLI command/options/defaults.
- Add source and destination selector resolution.
- Add short-ID support for source and destination IDs.
- Add `--after target` and `--after tree` handling.
- Add CLI unit and real CLI tests.

### Phase 3: Better Geometry

- Add point aliases: `top-left`, `top`, `right`, `bottom`, `left`.
- Add `--from-offset x,y` and `--to-offset x,y`.
- Add path modes: `linear`, `horizontal-then-vertical`, `vertical-then-horizontal`.
- Add optional window foreground/focus diagnostics.

### Phase 4: Routed Drop Mode

- Add `--mode routed`.
- Add `DataObject` construction options.
- Add routed event sequence tests.
- Document that routed mode tests destination handlers, not full app drag
  behavior.

## Open Questions

- Should `--after target` return the source, destination, or both? The design
  recommends destination for the first implementation.
- Should `drag` default `requireEnabled=true` for destination? Some valid drop
  targets may not report `IsEnabled=true`; this may need adjustment after real
  app testing.
- Do we need keyboard modifiers during drag, such as Ctrl for copy or Shift for
  move?
- Should physical drag be performed from the CLI process or injected target
  process? The target process has easier access to element geometry, so this
  design prefers target-side execution.
- How should failures during OS input be detected? A first version can report
  successful input emission and rely on `--after`/`wait` for semantic
  verification.
