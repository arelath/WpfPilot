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
also generates `.nupkg` and `.snupkg` files during the build.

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

The following commands passed while writing this document:

```powershell
.\build.ps1 build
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
- If a testhost reports a missing framework, install the x64 runtime for that
  target framework or skip that target locally.
- If `dotnet test --framework net452` reports no discovered tests, use the
  `vstest.console` command above with `/TestAdapterPath`.
