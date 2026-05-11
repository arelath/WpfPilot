Here are the highest-impact refactoring and cleanup tasks for your codebase, prioritized by performance, stability, and maintainability.

### 1. Remove Snoop Diagnostics and Heavy Property Bindings (Critical Performance/Memory Leak)
**Problem:** WpfPilot imported `TreeService`, `PropInfo`, and `DiagnosticContext` from the Snoop UI debugging tool. Because Snoop is an interactive visualizer, it sets up live WPF `Binding`s and `DispatcherTimer`s to watch for UI updates, and runs deep visual tree diagnostics (e.g., finding binding leaks, unfrozen freezables).
WpfPilot is an automation framework that takes point-in-time snapshots.
* `PropInfo.cs` creates a WPF `Binding` and a `DispatcherTimer` for *every requested property on every node* during a snapshot, and `Teardown()` is never called. This causes massive memory leaks and CPU overhead.
* `DiagnosticContext` aggressively analyzes the visual tree on every snapshot, but the resulting `DiagnosticItems` are never serialized or sent back to the client.

**Action:**
* **Delete** the `WpfPilot\Utility\WpfUtility\Diagnostics` folder and remove `DiagnosticContext` from `TreeService`.
* **Rewrite** property extraction in `TreeService.Construct`. Instead of instantiating `PropInfo` objects that hook into WPF bindings, use standard reflection (`TypeDescriptor.GetProperties` or `PropertyInfo.GetValue`) to read the properties safely once per snapshot.
* **Remove** `PropInfo.cs` entirely (or strip it down to just the static reflection helper methods).

**Status:** Implemented.

The Snoop diagnostics folder is removed, and `TreeService` no longer owns a `DiagnosticContext`. Snapshot property extraction now uses one-shot `TypeDescriptor`/dependency-property reads through a stripped-down static `PropInfo` helper, so requested properties are captured without creating WPF `Binding`s, `DependencyObject` wrappers, or `DispatcherTimer`s.

### 2. Streamline IPC Serialization (Performance & Allocations)
**Problem:** The Named Pipe IPC mechanism uses `MessagePacker`, which serializes objects to JSON, compresses them with `DeflateStream`, converts the compressed bytes to a Base64 string, and writes the string to the pipe using a newline `\n` delimiter. Base64 encoding inflates the payload size by 33% and creates massive, unnecessary string allocations on the LOH (Large Object Heap) for visual tree snapshots.

**Action:**
* Transition the Named Pipes to use **binary length-prefixed framing**. 
* Use `BinaryWriter`/`BinaryReader` to write a 4-byte length integer, followed directly by the `DeflateStream` bytes. This completely eliminates Base64 encoding/decoding and avoids huge string allocations.

**Status:** Implemented.

Named pipe traffic now uses compressed binary frames with a 4-byte length prefix. `MessagePacker` returns compressed bytes directly, and `NamedPipeClient`, `NamedPipeServer`, `ReusableNamedPipeServer`, and streaming writes use `WriteFrame`/`ReadFrame` instead of Base64 newline-delimited strings.

### 3. Consolidate Duplicated Native/Utility Code (Maintainability)
**Problem:** Because the Injector, the CLI, and the WpfPilot payload run in different contexts, several files have been copy-pasted across projects rather than shared.
* `WpfProcess.cs` is duplicated in `WpfPilot.Injector` and `WpfPilot.Interop`.
* `NativeMethods.cs` and `Structures.cs` are duplicated between `WpfPilot.Injector` and `WpfPilot.Utility.WindowsAPI`.

**Action:**
* Create a `WpfPilot.Shared` internal project, OR use MSBuild linking (`<Compile Include="..\WpfPilot\Utility\WindowsAPI\*.cs" />`) in the `.csproj` files to share this code. Having a single source of truth for P/Invokes prevents mismatched definitions and synchronization bugs.

### 4. Standardize Command Routing and Deserialization (Code Cleanup)
**Problem:** In `AppDriverPayload.cs`, the `CommandHandlers` dictionary maps string command names to handler functions. Inside *every* command handler (e.g., `ClickCommand.Process`, `InvokeCommand.Process`), the payload is manually deserialized via `CommandValueReader.Read<TRequest>(command.Value)`.

**Action:**
* Introduce a generic command handler interface or base class (e.g., `ICommandHandler<TRequest>`).
* Centralize the deserialization logic in `AppDriverPayload.ProcessCommand`. It should inspect the command kind, automatically deserialize to the correct `TRequest` type, and invoke `Execute(TRequest request, TreeService treeService)`. This removes boilerplate deserialization and type-casting from the 15+ command classes.

**Status:** Implemented.

`AppDriverPayload` now registers request-type-aware handlers and deserializes each command once before dispatch. Payload command classes accept typed request DTOs directly, so command behavior no longer repeats `CommandValueReader.Read<TRequest>(command.Value)` boilerplate.

### 5. Refine `SyncOverAsyncGuard` Limitations (Robustness)
**Problem:** `ExpressionPayloadSerializer.cs` implements a `SyncOverAsyncGuard` visitor that outright prevents developers from using `.Result`, `.GetAwaiter()`, or `.Wait()` in their `Invoke` expressions. While this prevents deadlocks, the check is naive (`node.Method.DeclaringType?.Name.StartsWith("Task")`) and might falsely flag unrelated methods. Furthermore, users might genuinely need to block on tasks in custom contexts.

**Action:**
* Check the exact type (e.g., `typeof(Task).IsAssignableFrom(node.Method.DeclaringType)`) instead of doing a string `StartsWith` check.
* Consider making this a warning rather than a hard exception, or provide a way for developers to bypass it if they know their target method utilizes `.ConfigureAwait(false)` safely.

**Status:** Implemented.

`SyncOverAsyncGuard` now checks actual `Task` assignability instead of type-name prefixes, avoiding false positives for unrelated task-like types. The default remains a hard exception because UI-thread sync-over-async can deadlock the target process, but advanced callers can opt out with `ExpressionPayloadOptions.AllowUnsafeSyncOverAsync = true`.

### 6. Cleanup `Primitive` Extensions (API Surface Bloat)
**Problem:** `PrimitiveExtensions.cs` defines ~40 extension methods (`IndexOf`, `Split`, `Replace`, `PadLeft`, etc.) directly on the `Primitive` struct that do nothing but proxy to the underlying string (`p.S.Split(...)`). 

**Action:**
* Rely on the existing implicit cast to `string?`, or encourage users to explicitly use the `.S` property when doing string manipulation. Removing `PrimitiveExtensions` reduces IntelliSense clutter and shrinks the API surface area.

### 7. Global Harmony Patching Considerations (Safety)
**Problem:** `AppHooks.cs` uses `HarmonyLib` to universally patch internal WPF methods like `MenuItem.UpdateIsPressed` and `MouseDevice.GetButtonState`. While necessary to fake mouse positioning for automated clicks, these patches alter the global behavior of the target AppDomain.

**Action:**
* Ensure `AppHooks.ResetMouseState` is absolutely bulletproof (e.g., always wrapped in `try/finally` blocks). If a test fails mid-execution and the left mouse button gets globally "stuck" in a Harmony patch returning `MouseButtonState.Pressed`, the target application will become completely unusable for the remainder of its lifecycle.

Here is the next tier of high-impact refactoring and cleanup tasks. These focus heavily on **concurrency bugs, reliability in CI/CD environments, and API correctness.**

### 1. Eradicate Sync-Over-Async in IPC and Wait Loops (Stability/Deadlocks)
**Problem:** In `NamedPipeClient.GetResponse` and the `AppDriver` wait loops, there is heavy use of `Task.Run(...)` and `Task.Delay(...)` followed immediately by `.GetAwaiter().GetResult()`. 
* Example: `TimeoutAfter<bool>(writeResponseTask, ...).GetAwaiter().GetResult()`.
Mixing async state machines with synchronous blocking is the leading cause of thread-pool starvation and random deadlocks, especially in test runners (like NUnit/xUnit) that tightly control synchronization contexts.

**Action:**
* **Go pure sync for blocking APIs:** If `GetElement` is synchronous, use `Thread.Sleep(ms)` instead of `Task.Delay(ms).GetAwaiter().GetResult()`. For the named pipes, use the synchronous `Stream.Read` / `Stream.Write` and rely on `NamedPipeClientStream.ReadTimeout` and `WriteTimeout` rather than wrapping async tasks in `TimeoutAfter`.
* **Expose `Async` equivalents:** Introduce `GetElementAsync` and `ScreenshotAsync` that are `async` all the way down, using proper `await` calls. 

### 2. Fix Exception-Driven Method Overload Resolution (Performance & Correctness)
**Problem:** In `ReflectionUtility.FindAndInvokeBestMatch`, the code tries to figure out which method overload to call by literally invoking them in a `foreach` loop and catching `ArgumentException`. 
Not only is throwing exceptions for control flow incredibly slow, but it is also **dangerous**: if the *target method itself* throws an `ArgumentException`, WpfPilot will catch it, assume it picked the wrong overload, and swallow the real error, eventually throwing a generic `"Failed to match any methods"` exception.

**Action:**
* Rewrite `ParametersMatch` in `ReflectionUtility` to thoroughly validate `Type.IsAssignableFrom` for every parameter *before* attempting `method.Invoke`.
* Remove the `try/catch (ArgumentException)` block in `FindAndInvokeBestMatch` so that exceptions thrown by the target application legitimately bubble up to the test runner.

**Status:** Implemented.

`GetCandidateMethods` now filters overloads with explicit parameter compatibility checks, including null handling for reference, nullable, and non-nullable value types. `FindAndInvokeBestMatch` no longer probes overloads by catching `ArgumentException`; it invokes the best prevalidated candidate once and rethrows target exceptions without masking them as overload mismatches.

### 3. Replace `Environment.TickCount` with `Stopwatch` (Reliability/Flakiness)
**Problem:** Throughout the codebase (e.g., `AppDriver.GetElement`, `Element.Screenshot`), timeouts are calculated using `Environment.TickCount - start < timeoutMs`. 
`Environment.TickCount` is a 32-bit integer that wraps around from `int.MaxValue` to `int.MinValue` every 24.9 days. If a test runs on a CI build server right as the tick count wraps around, `Environment.TickCount - start` becomes negative, resulting in immediate test failures or infinite loops.

**Action:**
* Replace all instances of `Environment.TickCount` with `Stopwatch.GetTimestamp()` (or simply instantiate a `Stopwatch`), which relies on high-resolution performance counters and does not suffer from the 24-day wrap-around bug.

### 4. Re-evaluate the Element Caching Strategy (Correctness/Flaky Tests)
**Problem:** `AppDriver` maintains an aggressive element cache (`IsElementCacheValid` / `TargetIdToElement`). The cache is only invalidated when a WpfPilot action is performed (like `Click` or `Type`), or when a previously unseen property is requested. 
*If the target application updates its own UI* (e.g., a background task finishes and updates a `TextBlock` to say "Done"), WpfPilot has no way of knowing. A test looping `appDriver.GetElement(x => x["Text"] == "Done")` will endlessly query the stale cache and fail with a Timeout.

**Action:**
* By default, `GetElement` / `GetElements` should force a fresh visual tree snapshot from the target app, bypassing the cache. 
* If you must cache for performance, add an explicit `.Refresh()` method to `AppDriver`, or implement a cache expiration (e.g., cache is only valid for 100ms) so that polling loops work correctly against dynamic UI.

### 5. Fix Thread-Unsafe File I/O in Global Crash Hooks (Side Effects)
**Problem:** In `AppDriverPayload.cs`, unhandled exceptions are caught and routed to `ExceptionLog.Handler`, which does a simple `File.WriteAllText(path, ...)`. If a background thread and the UI thread crash simultaneously, or multiple injected processes crash, this will throw an `IOException` (file in use), masking the actual application crash details.
Furthermore, `Temp.CleanStaleFiles()` is called from inside `AppConnection.CreateInjected`—a test framework shouldn't blindly delete files out of the global `%TEMP%` directory as a side effect of attaching to an app.

**Action:**
* Add a `lock` inside `ExceptionLog.Handler`, or append a GUID to the crash log filename so multiple threads/processes don't collide.
* Move `Temp.CleanStaleFiles()` to an explicit CLI command or cleanup script, rather than silently firing it during IPC connection setup. 

### 6. Remove Deep Object Graph Serialization on `Invoke` (Performance/OOM Risk)
**Problem:** `InvokeCommand.ProcessAsync` invokes arbitrary code in the target app. It wraps the result in `WrappedArg<object>` and checks if it's serializable. If an end-user accidentally returns a heavy WPF UI Element or a large View-Model via `Invoke`, `MessagePacker.Pack` (Newtonsoft.Json) will try to serialize the *entire object graph* because `MaxDepth` is set to `1000`. This will easily cause Out-Of-Memory (OOM) exceptions in the target app or freeze the IPC pipe.

**Action:**
* Restrict `Invoke` return values strictly to primitives, explicitly marked DTOs, or dynamically parsed scalar types. If an object cannot be serialized at a low depth (e.g., 5), throw a `SerializationException` *before* attempting to serialize the entire universe.
