// https://github.com/dotnet/runtime/issues/78270#issuecomment-1330402188
#pragma warning disable CA1852

using System;
using Faithlife.Build;
using static Faithlife.Build.DotNetRunner;

return BuildRunner.Execute(args, build =>
{
	build.AddDotNetTargets(
		new DotNetBuildSettings
		{
			SolutionPlatform = "x86", // Injector will auto build for x64 after x86 is done.
			// Required for the native injection DLL project.
			MSBuildSettings = new MSBuildSettings
			{
				Version = MSBuildVersion.VS2022,
			},
			NuGetApiKey = Environment.GetEnvironmentVariable("NUGET_API_KEY"),
			PackageSettings = new DotNetPackageSettings
			{
				PushTagOnPublish = x => $"v{x.Version}",
			},
		});

	build.Target("publish-cli")
		.Describe("Publishes WpfPilot.Cli to artifacts/WpfPilot.Cli/<Configuration>.")
		.Does(() => RunDotNet(new[]
		{
			"publish",
			"WpfPilot.Cli/WpfPilot.Cli.csproj",
			"--configuration",
			"Release",
			"--no-restore",
		}));
});
