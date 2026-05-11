This is an impressive, advanced codebase. Injecting payloads, establishing cross-process IPC, hooking WPF internals via Harmony, and serializing LINQ expressions over Named Pipes is no small feat.

Given the architecture of the project (CLI -> Named Pipe -> Injected WPF Payload), here are the highest-impact refactoring and cleanup tasks you should prioritize. These focus on reducing boilerplate, improving type safety, and preventing hard-to-debug runtime issues.

### 1. Centralize the CLI `try/catch` Boilerplate
**The Problem:** Every command handler in `WpfPilot.Cli.Commands` (e.g., `ClickCommandHandler`, `FindCommandHandler`, `RaiseCommandHandler`, etc.) repeats the exact same 30+ lines of `try/catch` logic mapping `CliAppSessionException`, `TargetResolutionException`, and `TimeoutException` to `WriteError()`.
**The Impact:** Massive code duplication. If you ever add a new exception type or change the error output format, you have to update ~15 files.
**The Fix:** Use the Template Method pattern in `CommandHandlerBase`.

*Before:* Every Handler has this:
```csharp
public override int Invoke(ParseResult parseResult) {
    try {
        // Do specific command logic
    } catch (ActionGateException ex) {
        return WriteError(parseResult, "command", new CliError(ex.Code, ex.Message));
    } catch (ElementResolutionException ex) { ... }
    // ... 5 more catch blocks ...
}
```

*After:* Move it to `CommandHandlerBase`:
```csharp
protected int ExecuteWithStandardErrorHandling(ParseResult parseResult, string commandName, Func<int> action)
{
    try 
    {
        return action();
    }
    catch (ActionGateException ex) { return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message)); }
    catch (ElementResolutionException ex) { return WriteError(parseResult, commandName, new CliError(ex.Code, ex.Message, ex.Candidates)); }
    // ... other standard catches ...
}
```
Then your Handlers become extremely clean:
```csharp
public override int Invoke(ParseResult parseResult) => ExecuteWithStandardErrorHandling(parseResult, "click", () => 
{
    // Just the business logic for click...
    return WriteSuccess(...);
});
```

### 2. Replace `dynamic` IPC Messages with Strongly Typed DTOs
**The Problem:** Cross-process communication via `NamedPipeClient` relies almost entirely on `dynamic` and anonymous types (`command.Respond(new { Value = "StaleElement" });`).
**The Impact:** Total loss of compile-time safety. A typo like `command["Timeoutms"]` instead of `command["TimeoutMs"]` won't be caught until runtime. Furthermore, `dynamic` adds DLR (Dynamic Language Runtime) overhead and complicates debugging.
**Status:** Implemented through the shared `WpfPilot.Contracts` namespace.

The payload now reads typed command records via `CommandValueReader.Read<T>()`, and the public/CLI client paths construct request records before sending. The named-pipe command wrapper now stores `object` values/responses rather than `dynamic`, while preserving dictionary-shaped command compatibility for existing tests and external callers.

### 3. Eliminate Magic Strings in the Protocol
**The Problem:** Magic strings like `"StaleElement"`, `"PendingResult"`, `"UnserializableResult"`, and `"TargetId"` are scattered as literals across both the CLI project, the Test project, and the injected Payload project. 
**The Impact:** If someone renames a property or changes a string casing on the server, the client breaks silently.
**Status:** Implemented for production protocol code through `ProtocolConstants`.

The constants are grouped by `Commands`, `Properties`, `Statuses`, and `StreamKinds`. Some tests intentionally keep literal dictionary payloads to prove backwards-compatible protocol handling.

### 4. Consolidate Duplicate P/Invoke (Win32 API) Code
**The Problem:** You have almost identical `NativeMethods.cs`, `Structures.cs`, and `User32.cs` files duplicated across the `WpfPilot`, `WpfPilot.Injector`, and `WpfPilot.Cli` components. 
**The Impact:** Violates DRY (Don't Repeat Yourself). A bug fix or signature update to `VirtualAllocEx` or `IsWow64Process` has to be made in 3 places.
**The Fix:** 
*   **Option A:** Use the [Microsoft.Windows.CsWin32](https://github.com/microsoft/CsWin32) source generator. You just provide a `NativeMethods.txt` file and it securely generates all the P/Invoke signatures for you at compile time.
*   **Option B:** If you want to keep your manual definitions, move them to a shared internal class library, or use `<Compile Include="..\Shared\NativeMethods.cs" />` in your csproj files to share the file across projects without copying the code.

### 5. Evaluate the Hand-Rolled Expression Serializer
**The Problem:** The `Aq.ExpressionJsonSerializer` namespace is a massive, hand-rolled AST parser that converts LINQ expressions to JSON. 
**The Impact:** Serializing Expressions is notoriously difficult and full of edge cases (e.g., several of your `ExpressionType` switches currently throw `NotSupportedException` or `NotImplementedException`). It is a huge maintenance burden.
**Status:** Migrated to **[Serialize.Linq](https://www.nuget.org/packages/Serialize.Linq/)** through `ExpressionPayloadSerializer`.

The replacement preserves the current `p:Eval` envelope shape (`Type = "p:Eval"`, `ExpressionJson = "<serialized LambdaExpression>"`) while changing the expression JSON payload itself to Serialize.Linq output. WpfPilot keeps a small adapter around Serialize.Linq to preserve product-specific behavior:
*   WPF member/static property access such as `Colors.Red` and `InputManager.Current.PrimaryKeyboardDevice` is kept as member access instead of being eagerly converted to runtime constants.
*   Captured local values can still be inlined by Serialize.Linq when appropriate.
*   Explicit guards still reject sync-over-async patterns like `Task.Result`, `Task.Wait()`, and `Task.GetAwaiter()`.
*   The injected payload loader now resolves and preloads `Serialize.Linq.dll`.

Follow-up risk: because this changes the inner `ExpressionJson` wire format, clients and injected payloads should be upgraded together. If WpfPilot ever needs cross-version payload compatibility, add a versioned eval envelope with dual readers.

### 6. Command Dispatcher Open/Closed Principle
**The Problem:** In `AppDriverPayload.ProcessCommand`, there is a giant `switch(commandKind)` statement mapping string names to handlers.
**The Impact:** Every time you add a new command, you must modify this central switch statement.
**The Fix:** Use a dictionary of handlers, or use Reflection once at startup to map handlers. 

**Status:** Implemented in `AppDriverPayload`.

`ProcessCommand` now dispatches through static handler dictionaries. UI-bound commands use an async `PayloadCommandHandler` map so `InvokeCommand.ProcessAsync` remains awaitable, while session/streaming commands (`Hello`, `PipeStatus`, `StartSending`, `StopSending`) stay in a small immediate-handler map and continue to bypass UI-thread tree construction.

```csharp
// Map them once
private static readonly Dictionary<string, Action<Command, TreeService, ReusablePipeSession?>> _handlers = new()
{
    [nameof(PingCommand)] = (c, ts, rs) => PingCommand.Process(c, ts),
    [nameof(ClickCommand)] = (c, ts, rs) => ClickCommand.Process(c, ts.RootTreeItem),
    // ...
};

// Dispatch easily
if (_handlers.TryGetValue(commandKind, out var handler)) {
    handler(command, treeService, reusableSession);
} else {
    command.Respond(new { Error = $"Unsupported: {commandKind}" });
}
```

### 7. Dependency Sandboxing (Newtonsoft.Json)
**The Problem:** Your injected payload loads `Newtonsoft.Json` into the target WPF app's `AppDomain` using `Assembly.UnsafeLoadFrom`.
**The Impact:** If the target application *also* uses `Newtonsoft.Json`, but a wildly different version, you can cause `MissingMethodException`s in either your code or the host app's code because .NET Framework shares the AppDomain.
**The Fix:** 
Since your project targets .NET Core 3.1 / .NET 5+ (which supports `System.Text.Json`), consider completely removing `Newtonsoft.Json` from the payload in favor of the built-in `System.Text.Json`. If you *must* use Newtonsoft on .NET Framework 4.6.1, consider using ILRepack or Costura to "internalize" Newtonsoft so its namespace is rewritten (e.g., `WpfPilot.Hidden.Newtonsoft`) and doesn't collide with the host app.

Here are the next high-impact areas to tackle. These focus on **performance bottlenecks**, **concurrency/deadlock risks**, and **architectural separation of concerns**, which are critical for an enterprise-grade UI automation framework.

### 1. Shift Element Filtering to the Server-Side (Massive Performance Win)
**The Problem:** Look closely at `AppDriver.DoGetElement(...)`. Currently, to find a single button, WpfPilot requests the **entire Visual Tree** (`GetVisualTreeCommand`), serializes it, sends it over the Named Pipe, deserializes it on the client, and *then* iterates over it using the local `matcher` lambda. 
**The Impact:** In a large WPF application (e.g., a data grid with 10,000+ visuals), serializing and transmitting the entire tree over IPC for every `GetElement` call will cause test execution to crawl to a halt and spike CPU/Memory usage.
**The Fix:** You already have the `Eval.SerializeCode()` mechanism! Use it to send the search predicate to the injected payload and execute the search *inside* the WPF process. Only return the ID/Properties of the matched element.

**Status:** Implemented with `FindElementCommand`.

`AppDriver.GetElement(...)` and `GetElements(...)` now take expression predicates, serialize the matcher with `Eval.SerializeCode()`, and ask the injected payload to evaluate it against projected `Element` instances on the UI thread. The client receives only the matched node payloads for normal search calls; full visual-tree refresh is still available lazily for property expansion, parent/child traversal, and stale-element recovery.

*Before (Client pulls data to search):*
```csharp
// AppDriver.cs
var response = Channel.GetResponse(new { Kind = "GetVisualTreeCommand" });
List<Node> nodes = response; // Entire tree transferred!
foreach(var element in nodes) { if (matcher(element)) return element; }
```
*After (Client pushes search to server):*
```csharp
// AppDriver.cs
var response = Channel.GetResponse(new { 
    Kind = "FindElementCommand", 
    MatcherCode = Eval.SerializeCode(matcher) // Send the lambda to WPF!
});
// Target app evaluates the tree locally, returns ONLY the matching node.
```

### 2. Eradicate "Sync-over-Async" Deadlock Risks
**The Problem:** In `ThreadUtility.cs`, you are explicitly forcing asynchronous WPF Dispatcher code to run synchronously using `.GetAwaiter().GetResult()`.
```csharp
// ThreadUtility.cs
var result = dispatcher.InvokeAsync(async () => { await action(appRoot); });
result.GetAwaiter().GetResult(); // <--- DANGEROUS
```
**The Impact:** This is the #1 cause of deadlocks in .NET UI applications. If the `action` awaits something that requires the UI thread context to resume, but the UI thread is currently blocked on `.GetAwaiter().GetResult()`, your test suite will freeze forever.
**Status:** Implemented in `ThreadUtility`.

The UI-thread helper is now split into two explicit paths:
*   `RunOnUIThread(Action<object>)` uses synchronous `Dispatcher.Invoke` for inherently synchronous work such as startup hooks and streaming snapshot capture.
*   `RunOnUIThreadAsync(Func<object, Task>)` schedules the async action on the dispatcher and awaits the returned task without blocking the UI thread. Payload command dispatch uses this path, so awaited command work can resume on the dispatcher instead of deadlocking behind a blocking wait.

```csharp
public static async Task<UIThreadRunResult> RunOnUIThreadAsync(Func<object, Task> action)
{
    var actionTask = await dispatcher.InvokeAsync(() => action(appRoot)).Task;
    await actionTask;
}
```

### 3. Break Up the `Element` God Class
**The Problem:** The `Element.cs` class is 600+ lines long and acts as a "God Class". It knows how to Click, DoubleClick, Focus, SelectText, Check, Uncheck, Scroll, Screenshot, and interact with the IPC channel.
**The Impact:** As you add support for more complex WPF controls (DataGrids, TreeViews, Sliders), `Element.cs` will become unmaintainable. Furthermore, a user can currently call `.Check()` on a `TextBlock`, which makes no sense.
**The Fix:** Keep `Element` strictly as a proxy for properties/state. Use **Extension Methods** or **Pattern implementations** for specific control behaviors.

*Future Architecture:*
```csharp
public class Element {
    public string TargetId { get; }
    public Primitive this[string propName] { get; }
    public Element As<T>() where T : ControlPattern => ...
}

// Extension methods organized by control type
public static class CheckBoxExtensions {
    public static Element Check(this Element el) => el.SetProperty("IsChecked", true);
}

// Usage in tests:
appDriver.GetElement(x => x["Name"] == "MyCheck").Check();
```

### 4. Remove Blind `catch {}` Blocks
**The Problem:** Throughout the codebase, there are several empty catch blocks (often referred to as "Pokemon Catching" - gotta catch 'em all). 
*   `PropInfo.cs`: `catch (Exception) { /* warning: i saw a problem get swallowed... */ }`
*   `PropInfo.cs`: `catch { }` inside `StringValue` setter.
*   `UIHighlight.cs`: `catch { // This method is a "best attempt"... }`
**The Impact:** When a test fails in a CI/CD pipeline, diagnosing *why* is impossible if the framework silently swallowed an `UnauthorizedAccessException`, an `OutOfMemoryException`, or a `TargetInvocationException`.
**The Fix:** 
1. Never catch `Exception` unless logging it and rethrowing, or logging it at the highest boundary.
2. Only catch the *specific* exceptions you expect (e.g., `catch (IOException)` or `catch (InvalidCastException)`).

### 5. Harden Named Pipe Cleanup
**The Problem:** In `AppConnection.cs` and `NamedPipeClient.cs`, you create `NamedPipeClientStream` objects. If the injected WPF process crashes hard (e.g., `Environment.FailFast` or an Access Violation) while the CLI is waiting for a response, the Named Pipe handles can get orphaned or stuck in `WAIT` states.
**The Impact:** Subsequent test runs might fail with "Pipe in use" errors, or zombie threads will keep the test runner process alive indefinitely.
**The Fix:** 
Always pass a `CancellationToken` to pipe operations, and tie that token to the target process lifetime.
```csharp
// Example using Process.WaitForExitAsync (C# 5.0 / .NET Core)
using var cts = new CancellationTokenSource();
var processExitTask = targetProcess.WaitForExitAsync(cts.Token);
var pipeReadTask = reader.ReadLineAsync(cts.Token); // Pass token to pipe

var completed = await Task.WhenAny(processExitTask, pipeReadTask);
if (completed == processExitTask) {
    throw new TargetExitedException("WPF App crashed while waiting for pipe.");
}
```

### 6. Address the Memory Leak in `Element` Caching
**The Problem:** `AppDriver.cs` maintains `Dictionary<string, List<Element>> TargetIdToElement`. While there is logic in `RefreshVisualTree` to remove stale elements, `TargetIdToElement` holds strong references to `Element` objects, which in turn hold `Action` delegates that capture the `AppDriver` instance.
**The Impact:** Over a long-running test suite (e.g., hundreds of tests reusing the same `AppDriver` instance), you will accumulate garbage and memory will spike.
**The Fix:** 
If elements are meant to be transient/short-lived, consider using `WeakReference<Element>` in your tracking dictionary, or clear the cache completely between explicit test steps.

```csharp
// Instead of List<Element>, allow GC to collect elements users are no longer holding
private Dictionary<string, List<WeakReference<Element>>> TargetIdToElement { get; }
```
