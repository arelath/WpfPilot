# Architecture

WpfPilot is a WPF automation library for tests. It does not use Microsoft UI
Automation. Instead, the test process launches or attaches to a WPF process,
injects the `WpfPilot` assembly into that process, and drives the app by sending
commands to an in-process payload over a named pipe.

The design is centered on the WPF visual tree. The client side asks the payload
for a serialized snapshot of relevant visual tree nodes, exposes those nodes as
`Element` objects, and sends targeted commands back to the payload when a test
clicks, sets a property, raises an event, invokes code, or captures a screenshot.

## Projects

- `WpfPilot`: main library consumed by tests. It contains the public API, pipe
  client/server code, injected managed payload, command handlers, visual tree
  wrappers, expression serialization, assertions, and Windows helpers.
- `WpfPilot.Injector`: architecture-specific helper executable. The main
  library starts either the x86 or x64 copy so injection happens from a process
  with the same architecture as the app under test.
- `WpfPilot.InjectionDll`: native DLL loaded into the target process. It finds
  the appropriate CLR host for .NET Framework, .NET Core 3.1, or .NET 5+ and
  calls the managed payload entry point.
- `WpfPilot.Tests`: NUnit coverage for public behavior, pipe serialization,
  expression/argument mapping, primitive behavior, keyboard input, and visual
  tree serialization.
- `WpfPilot.ExampleApp`: WPF application used by the tests to exercise buttons,
  text boxes, menus, context menus, expanders, popups, secondary windows, and
  screenshots.
- `tools/Build`: build tooling.

## Runtime Roles

- Test process: owns `AppDriver`, `Element`, `Keyboard`, and the named pipe
  client. This is usually the NUnit, MSTest, xUnit, or other test runner.
- Target WPF process: owns the real WPF controls. After injection, it also hosts
  `AppDriverPayload` and the named pipe server.
- Injector executable: a short-lived process that performs same-architecture
  native injection.
- Native injection DLL: loaded into the target process to bridge from unmanaged
  injection to managed `WpfPilot.AppDriverPayload.AppDriverPayload.StartAppDriver`.

## Startup Flow

1. A test calls `AppDriver.Launch(...)`, `AppDriver.Launch(ProcessStartInfo)`,
   `AppDriver.AttachTo(int)`, or `AppDriver.AttachTo(string)`.
2. `AppDriver` wraps the target `Process` in `Interop.WpfProcess`, which opens a
   process handle, detects x86/x64 architecture, and determines the supported
   framework family from loaded modules.
3. `AppDriver` creates a unique pipe name in the form
   `pid-{processId}-{guid}`.
4. `Interop.Injector.InjectAppDriver` chooses
   `WpfPilotResources\x86\WpfPilot.Injector.exe` or
   `WpfPilotResources\x64\WpfPilot.Injector.exe` and passes:
   `pipeName?dllRootDirectory?processId`.
5. `WpfPilot.Injector` finds the target process and loads
   `WpfPilot.InjectionDll.x86.dll` or `WpfPilot.InjectionDll.x64.dll` into it.
6. The native DLL exports `ExecuteInDefaultAppDomain`. It receives a delimited
   parameter string, selects a framework executor, and calls the managed payload
   method:
   `WpfPilot.AppDriverPayload.AppDriverPayload.StartAppDriver`.
7. `StartAppDriver` installs assembly resolution and unhandled exception logging,
   loads dependency DLLs, and starts `CommandLoop(pipeName)` on a background
   thread.
8. `AppDriver` creates a `NamedPipeClient`, connects to the payload, and begins
   sending automation commands.

```text
test code
  -> AppDriver
  -> WpfPilot.Injector.exe
  -> WpfPilot.InjectionDll.*.dll in target process
  -> AppDriverPayload.StartAppDriver
  -> NamedPipeServer command loop
  <- NamedPipeClient request/response calls
```

## Public API Classes

- `AppDriver`: the top-level test API. It launches or attaches to an app,
  injects the payload, manages the pipe channel, finds elements, captures app
  screenshots, records video with FFmpeg, and exposes `Keyboard`.
- `Element`: client-side handle for a WPF object in the target visual tree. It
  stores `TargetId`, `TypeName`, parent/child IDs, cached properties, and the
  pipe channel. It provides user-facing operations such as `Click`, `RightClick`,
  `DoubleClick`, `Focus`, `Type`, `SetProperty`, `Invoke`, `InvokeAsync`,
  `RaiseEvent`, `Assert`, and element screenshots.
- `Element<T>`: .NET 5+ fluent base class for custom elements. It returns the
  derived element type from chaining methods.
- `Primitive`: wrapper around remote property values. It preserves natural
  comparisons, arithmetic, boolean behavior, string helpers, and explicit
  conversion through `To<T>()`.
- `PrimitiveExtensions`: string-like helpers for `Primitive`, plus
  `ToPrimitive()` for sending typed values through `SetProperty`.
- `Keyboard`: process-level keyboard helper. `Press` and `Type` use Win32
  `SendInput`, while `Element.Type` sends a WPF `PreviewTextInput` event through
  the injected payload.
- `Assertable` and assertion helpers: retry assertions against `Element`
  predicates and format diagnostic messages with expression values.
- `ReflectionExtensions`: convenience methods used by tests and payload code to
  invoke members, fields, and properties with public or non-public binding flags.
- `ImageFormat`: supported screenshot formats: `Png`, `Jpeg`, `Bmp`, and `Gif`.

## Interop And Injection Classes

- `Interop.WpfProcess`: wraps the target process handle, architecture, and
  supported framework family. It rejects ARM processes.
- `Interop.Injector`: client-side launcher for the packaged injector executable.
- `WpfPilot.Injector.Injector`: managed injection driver. It writes parameters
  into the remote process with Win32 APIs, loads the native injection DLL, calls
  `ExecuteInDefaultAppDomain`, then unloads the injection DLL.
- `WpfPilot.InjectionDll` executors: native code that uses CLR hosting APIs to
  call the managed payload in .NET Framework or .NET Core/.NET 5+ processes.
- `NamedPipeClient` and `NamedPipeServer`: synchronous request/response channel.
- `MessagePacker`: serializes logical messages to JSON with type metadata,
  deflate-compresses them, and base64-encodes them for newline-delimited pipe
  transport.
- `Eval`: wraps serialized expression trees that should be compiled and executed
  in the target process.
- `WrappedArg<T>`: wraps values so Newtonsoft.Json preserves useful runtime type
  information across the pipe.
- `ArgsMapper`: converts `Eval` values to compiled delegates and `WrappedArg`
  values back to their underlying `Value`.
- `RobustContractResolver`: allows JSON deserialization of objects with
  non-public constructors when no default constructor is available.

## Injected Payload

- `AppDriverPayload`: managed entry point and command loop that runs inside the
  target process. It receives pipe commands, switches to the WPF dispatcher,
  builds a current visual tree, dispatches command handlers, and writes exactly
  one response.
- `ClickCommand`: finds the target object by `TargetId`, fakes mouse state, and
  raises trusted WPF mouse down/up events. Right-click also opens a WPF
  `ContextMenu` when one is attached.
- `RaiseEventCommand`: deserializes an expression that creates
  `RoutedEventArgs`, selects the target, fakes mouse state for mouse events, and
  raises the routed event.
- `InvokeCommand`: deserializes an expression delegate, invokes it against the
  target, awaits returned tasks when needed, and returns a wrapped result if it
  can be serialized.
- `SetPropertyCommand`: unwraps a literal or expression value and sets a CLR
  property on the target. String values are converted back to common WPF types
  such as enum values, brushes, sizes, points, thicknesses, rectangles, and font
  values.
- `GetVisualTreeCommand`: returns the serialized visual tree snapshot collected
  by `TreeService`.
- `ScreenshotCommand`: renders the app window or an element with
  `RenderTargetBitmap` and returns image bytes as base64.
- `AppHooks`: Harmony patches used to make simulated interactions behave like
  real mouse interactions for WPF controls that inspect mouse state or mouse
  position.
- `KeyboardInput`: creates and processes a WPF `TextCompositionEventArgs` for
  `Element.Type`.

## Visual Tree Model

`TreeService` is adapted from Snoop-style visual tree inspection. On each
command, the payload constructs a fresh tree from the current WPF roots. If an
`Application` root is available, it wraps the application and other
`PresentationSource` roots in `AppRoots`.

Each `TreeItem` wraps a target object and exposes children from the visual tree.
Specialized subclasses handle windows, applications, popups, images,
automation peers, resource dictionaries, child windows, and web browser nodes.

For `GetVisualTreeCommand`, `TreeService` also records `AllNodes`. Each node
contains:

- `TargetId`: a GUID assigned through a `ConditionalWeakTable` for the lifetime
  of the target object.
- `TypeName`: the target object's CLR type name.
- `Properties`: requested property names mapped to wrapped values.
- `ParentId`: parent target ID when available.
- `ChildIds`: child target IDs.

`TargetId` is stable only while the same target object lives in the same
process. It is not stable across app runs and can change when controls are
destroyed and recreated.

## Element Cache And Stale Elements

`AppDriver` keeps a dictionary from `TargetId` to all `Element` wrappers that
refer to that target. This lets multiple `Element` instances refresh together
when a new visual tree snapshot arrives.

The initial property set comes from `PropNameDefaults`. If a matcher or test
accesses a property that is not currently tracked, `Element.this[string]` calls
back into `AppDriver`, adds the property name, refreshes the visual tree, and
keeps the cache warm.

Actions such as clicks, property sets, invocations, and keyboard input call
`OnAction`, which invalidates the element cache. The next query refreshes the
visual tree.

When the payload returns `StaleElement`, `Element` asks `AppDriver` to refresh
the tree and repair the stale handle. The repair heuristic prefers matching
automation ID or automation name, then WPF name, title, the original matcher,
and matching dimensions. If no replacement can be found, the operation throws.

## Threading Model

The pipe server loop runs on a background thread inside the target process. Each
command is handled under a lock so only one command is processed at a time.

For every command, the payload calls `ThreadUtility.RunOnUIThread`, which scans
`PresentationSource.CurrentSources`, chooses the application dispatcher when it
can, and invokes command work on that dispatcher. This keeps visual tree
inspection and WPF interaction on the UI thread.

The command loop also starts a companion STA task that watches for a blocking
`Window.ShowDialog` call or timeout. If the command is still pending and has not
responded, the payload returns `PendingResult`.

## Process Lifetime And Recovery

`AppDriver.Dispose` kills the target process if it has not exited, even when the
driver attached to an existing process. Test code should treat an `AppDriver` as
owning the target process for the duration of the test.

`NamedPipeClient` checks the target process exit code before and after pipe
operations. If the app crashed, `ProcessUtility` looks for a crash log named
`{pipeName}-crash.txt` and includes the last unhandled exception in the thrown
error.

If the pipe disconnects while the app is still running, the client reinjects the
payload and reconnects. This supports apps that close an initial window and open
another window later in the same process.
