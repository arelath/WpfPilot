# WpfPilot Internals

This folder documents how the WpfPilot codebase is put together and how the
test process talks to the injected payload inside the WPF application under
test.

- [Architecture](Architecture.md) describes the projects, runtime roles,
  startup path, important classes, and design decisions.
- [How to Build and Test](HowToBuildAndTest.md) explains the Visual Studio
  MSBuild build path, prerequisites, and test commands for each target framework.
- [Protocol](Protocol.md) describes the named pipe transport, message packing,
  request and response shapes, command schemas, and status/error values.
- [CLI Design](CLIDesign/README.md) proposes a command line tool for LLM agents
  to inspect and interact with a running WPF app without closing it.
- [CLI Architecture](CLIDesign/Architecture.md) describes the CLI app classes
  and the WpfPilot changes needed for reusable pipes and controlled streaming.
- [CLI Milestones](CLIDesign/Milestones.md) breaks the CLI implementation into
  completion milestones.

The source code is still the final source of truth. These docs are written from
the current implementation in `WpfPilot`, `WpfPilot.Injector`,
`WpfPilot.InjectionDll`, `WpfPilot.Tests`, and `WpfPilot.ExampleApp`.
