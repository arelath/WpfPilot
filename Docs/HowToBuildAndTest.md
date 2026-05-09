# How to Build and Test

This repository must be built on Windows with Visual Studio MSBuild because the
solution includes `WpfPilot.InjectionDll`, a native C++ project. Use
`build.ps1` or Visual Studio `msbuild` for full solution builds; `dotnet build
WpfPilot.sln` does not handle this mixed solution correctly.

## Prerequisites

- Visual Studio 2022 or Build Tools for Visual Studio 2022 with the components
  listed in `.vsconfig`, especially MSBuild, .NET desktop development, Desktop
  development with C++, VC++ x86/x64 tools, and the Windows 10 SDK.
- A .NET SDK and the .NET 7 runtime for the `tools/Build` helper, which targets
  `net7.0`.
- The .NET Framework 4.5.2 Developer Pack or targeting pack for `net452`.
- The x64 .NET runtimes for any test target frameworks you plan to run.

## Build

From Developer PowerShell for VS 2022, run:

```powershell
.\build.ps1 build
```

The default build is `Release|x86`. Use the `x86` solution platform even on
64-bit Windows: the x86 build triggers project targets that also build and copy
the x64 injector and native DLL resources.

To build a different configuration:

```powershell
.\build.ps1 build --configuration Debug --platform x86
```

The manual MSBuild equivalent for the default build is:

```powershell
msbuild .\WpfPilot.sln /t:Restore /p:Configuration=Release /p:Platform=x86 /m /v:minimal
msbuild .\WpfPilot.sln /t:Build /p:Configuration=Release /p:Platform=x86 /m /v:minimal
```

Build output is written under `bin/`, `WpfPilot/bin/<Configuration>/`,
`WpfPilot.Tests/bin/`, and `WpfPilot.ExampleApp/bin/`. The `WpfPilot` project
also generates `.nupkg` and `.snupkg` files during the build. The CLI project
builds as part of the solution under `bin/<Configuration>/net8.0-windows/`.

## Publish The CLI

The CLI is intentionally published as a framework-dependent artifact, not packed
into the `WpfPilot` NuGet package. From the repository root:

```powershell
.\build.ps1 publish-cli
```

The target above publishes the release artifact to
`artifacts\WpfPilot.Cli\Release`. The direct `dotnet publish` equivalent is:

```powershell
dotnet publish .\WpfPilot.Cli\WpfPilot.Cli.csproj --configuration Release --output .\artifacts\WpfPilot.Cli\Release\
```

The published folder includes `WpfPilot.Cli.exe`, its runtime config, managed
dependencies, WpfPilot injector resources, and target-framework-specific payload
folders under `payloads\netframework`, `payloads\netcoreapp`, and
`payloads\dotnet`. A quick artifact smoke test is:

```powershell
.\artifacts\WpfPilot.Cli\Release\WpfPilot.Cli.exe processes --name unlikely-wpfpilot-process-name
```

## Test

The tests are NUnit tests and run in STA. Several fixtures launch
`WpfPilot.ExampleApp` from this hard-coded shape:

```text
WpfPilot.ExampleApp/bin/x64/Debug/<target-framework>/WpfPilot.ExampleApp.exe
```

Before running tests, build both Debug platforms:

```powershell
.\build.ps1 build --configuration Debug --platform x86
.\build.ps1 build --configuration Debug --platform x64
```

The first command builds the native resources and helper executables; the second
command creates the `x64\Debug` example-app outputs that the UI tests expect.

Run .NET and .NET Core target frameworks one at a time. For example:

```powershell
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework net8.0-windows -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
```

Replace `net8.0-windows` with any installed target framework:

```text
net9.0-windows
net8.0-windows
net7.0-windows
net6.0-windows
net5.0-windows
netcoreapp3.1
```

Do not run all target frameworks in one `dotnet test` invocation. Some tests use
shared named pipe names, so parallel target-framework runs can collide with each
other.

Run the CLI test project separately:

```powershell
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Debug --no-restore -- NUnit.NumberOfTestWorkers=1
```

The CLI test project includes real end-to-end tests that launch
`WpfPilot.ExampleApp` and run the built `WpfPilot.Cli.exe` as a child process.
It also includes publish-artifact verification. Run it with one NUnit worker so
the real process, pipe, and publish tests do not compete for the same output
files or reusable pipe state.
Those tests look for a net8.0 ExampleApp artifact in this order:
`x64\Debug`, `x64\Release`, `x86\Release`, then `x86\Debug`. From a clean tree,
build at least the preferred x64 Debug artifact first:

```powershell
dotnet build .\WpfPilot.ExampleApp\WpfPilot.ExampleApp.csproj --configuration Debug --framework net8.0-windows -p:Platform=x64
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Debug --no-restore -- NUnit.NumberOfTestWorkers=1
```

A PowerShell loop is convenient once the required runtimes are installed:

```powershell
$frameworks = @(
  "net9.0-windows",
  "net8.0-windows",
  "net7.0-windows",
  "net6.0-windows",
  "net5.0-windows",
  "netcoreapp3.1"
)

foreach ($framework in $frameworks) {
  dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj `
    --configuration Debug `
    --framework $framework `
    -p:Platform=x64 `
    --no-build `
    --no-restore `
    -- RunConfiguration.DisableParallelization=true

  if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
  }
}
```

Run the .NET Framework 4.5.2 target with Visual Studio `vstest.console` and the
NUnit adapter path:

```powershell
vstest.console .\WpfPilot.Tests\bin\x64\Debug\net452\WpfPilot.Tests.dll /Platform:x64 /TestAdapterPath:"$env:USERPROFILE\.nuget\packages\nunit3testadapter\4.5.0\build\net462"
```

If `vstest.console` is not on `PATH`, run the command from Developer PowerShell
for Visual Studio or call the executable from the Visual Studio
`Common7\IDE\Extensions\TestPlatform` directory.

## Verified Locally

Final CLI implementation verification on May 8, 2026:

```powershell
msbuild .\WpfPilot.sln /t:Build /p:Configuration=Release /p:Platform=x86 /m /v:minimal
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Release --no-build --no-restore
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Release --framework net8.0-windows -p:Platform=x86 --no-build --no-restore
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Release --framework net8.0-windows -p:Platform=x86 --no-build --no-restore --filter "FullyQualifiedName~ProtocolCommandTests|FullyQualifiedName~ReusablePipeSessionTests|FullyQualifiedName~StreamingCommandTests|FullyQualifiedName~ReusablePipeServerTests|FullyQualifiedName~InjectorArgumentTests|FullyQualifiedName~VisualTreeSnapshotTests"
dotnet publish .\WpfPilot.Cli\WpfPilot.Cli.csproj --configuration Release --no-restore --output .\artifacts\WpfPilot.Cli\Release\ /v:minimal
.\artifacts\WpfPilot.Cli\Release\WpfPilot.Cli.exe processes --name unlikely-wpfpilot-process-name
```

The full WpfPilot `net8.0-windows` Release x86 suite passed, followed by the
focused protocol/streaming subset used while iterating on the reusable CLI
payload work. The older multi-framework Debug x64 layout is documented below.

Additional follow-up verification on May 8, 2026 after adding the real CLI
end-to-end harness:

```powershell
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Debug --no-restore -- NUnit.NumberOfTestWorkers=1
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --framework net8.0-windows --configuration Release -p:Platform=x86 --filter "CommandValueReaderTests|ProtocolCommandTests|ReusablePipeSessionTests|StreamingCommandTests|ReusablePipeServerTests|VisualTreeSnapshotTests" --no-restore
dotnet publish .\WpfPilot.Cli\WpfPilot.Cli.csproj --configuration Release --no-restore
.\artifacts\WpfPilot.Cli\Release\WpfPilot.Cli.exe processes --name unlikely-wpfpilot-process-name
```

Results: CLI tests passed `103/103`, including `RealCliEndToEndTests` against
the x64 Debug net8.0 ExampleApp artifact. The focused WpfPilot payload/protocol
subset passed `28/28` on `net8.0-windows` Release x86. The published artifact
smoke test returned a successful JSON envelope with an empty process list.

Follow-up verification on May 8, 2026 after reliability, packaging, and
documentation cleanup:

```powershell
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Debug --no-restore -- NUnit.NumberOfTestWorkers=1
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --framework net8.0-windows --configuration Release -p:Platform=x86 --no-restore --filter "ReusablePipeSessionTests|StreamingCommandTests|ReusablePipeServerTests"
.\build.ps1 publish-cli
```

Results: CLI tests passed `134/134` with one NUnit worker. The focused
target-side reusable pipe and streaming tests passed `21/21` on
`net8.0-windows` Release x86. Real CLI stream coverage verified start, message,
and stop envelopes for all stream kinds, plus idle cleanup after abrupt stream
client disconnect. `publish-cli` produced the Release artifact under
`artifacts\WpfPilot.Cli\Release`.

The following commands passed while writing this document:

```powershell
.\build.ps1 build
msbuild .\WpfPilot.sln /t:Build /p:Configuration=Release /p:Platform=x86 /m /v:minimal
dotnet test .\WpfPilot.Cli.Tests\WpfPilot.Cli.Tests.csproj --configuration Release --no-build --no-restore
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Release --framework net8.0-windows -p:Platform=x86 --no-build --no-restore --filter "FullyQualifiedName~ProtocolCommandTests|FullyQualifiedName~ReusablePipeSessionTests|FullyQualifiedName~StreamingCommandTests|FullyQualifiedName~ReusablePipeServerTests|FullyQualifiedName~InjectorArgumentTests"
dotnet publish .\WpfPilot.Cli\WpfPilot.Cli.csproj --configuration Release --no-restore --output .\artifacts\WpfPilot.Cli\Release\ /v:minimal
.\artifacts\WpfPilot.Cli\Release\WpfPilot.Cli.exe processes --name unlikely-wpfpilot-process-name
.\build.ps1 build --configuration Debug --platform x86
.\build.ps1 build --configuration Debug --platform x64
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework net9.0-windows -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework net8.0-windows -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework net7.0-windows -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework net5.0-windows -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
dotnet test .\WpfPilot.Tests\WpfPilot.Tests.csproj --configuration Debug --framework netcoreapp3.1 -p:Platform=x64 --no-build --no-restore -- RunConfiguration.DisableParallelization=true
vstest.console .\WpfPilot.Tests\bin\x64\Debug\net452\WpfPilot.Tests.dll /Platform:x64 /TestAdapterPath:"$env:USERPROFILE\.nuget\packages\nunit3testadapter\4.5.0\build\net462"
```

The `net6.0-windows` test command was not run to completion on this machine
because the x64 .NET 6 runtime was not installed. Install that runtime, or remove
`net6.0-windows` from the loop when testing locally.

## Troubleshooting

- If `dotnet build WpfPilot.sln` fails with `MSB4057: The target
  "GetTargetPath" does not exist in the project`, use `build.ps1` or Visual
  Studio `msbuild` instead.
- If a test says it cannot find `WpfPilot.ExampleApp` under `x64\Debug`, run
  `.\build.ps1 build --configuration Debug --platform x64`.
- If the full CLI test project hangs under default parallel execution, rerun it
  with `-- NUnit.NumberOfTestWorkers=1`; the real CLI and publish tests are
  intentionally serialized.
- If a target app has already loaded `WpfPilot.dll` from a build output folder,
  Windows may lock that file and block rebuilding the same configuration. Close
  the target app or publish to a fresh output folder before rebuilding.
- If a testhost reports a missing framework, install the x64 runtime for that
  target framework or skip that target locally.
- If `dotnet test --framework net452` reports no discovered tests, use the
  `vstest.console` command above with `/TestAdapterPath`.
