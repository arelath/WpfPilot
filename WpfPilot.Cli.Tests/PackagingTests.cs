namespace WpfPilot.Cli.Tests;

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;

[TestFixture]
[NonParallelizable]
public sealed class PackagingTests
{
	[Test]
	public void BuildScriptDeclaresPublishCliTarget()
	{
		var buildScript = File.ReadAllText(Path.Combine(FindRepoRoot(), "tools", "Build", "Build.cs"));

		StringAssert.Contains("publish-cli", buildScript);
		StringAssert.Contains("WpfPilot.Cli/WpfPilot.Cli.csproj", buildScript);
		StringAssert.Contains("--configuration", buildScript);
		StringAssert.Contains("Release", buildScript);
	}

	[Test]
	public void PublishedCliArtifactContainsRequiredFilesAndRuns()
	{
		var artifactRoot = PublishCliArtifact();
		var requiredFiles = new[]
		{
			"WpfPilot.Cli.exe",
			"WpfPilot.Cli.dll",
			"WpfPilot.Cli.deps.json",
			"WpfPilot.Cli.runtimeconfig.json",
			"WpfPilot.dll",
			Path.Combine("contentFiles", "any", "any", "WpfPilotResources", "WpfPilot.InjectionDll.x86.dll"),
			Path.Combine("contentFiles", "any", "any", "WpfPilotResources", "WpfPilot.InjectionDll.x64.dll"),
			Path.Combine("contentFiles", "any", "any", "WpfPilotResources", "x86", "WpfPilot.Injector.exe"),
			Path.Combine("contentFiles", "any", "any", "WpfPilotResources", "x64", "WpfPilot.Injector.exe"),
			Path.Combine("payloads", "netframework", "WpfPilot.dll"),
			Path.Combine("payloads", "netframework", "System.ValueTuple.dll"),
			Path.Combine("payloads", "netcoreapp", "WpfPilot.dll"),
			Path.Combine("payloads", "dotnet", "WpfPilot.dll"),
		};

		foreach (var relativePath in requiredFiles)
		{
			var path = Path.Combine(new[] { artifactRoot }.Concat(relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).ToArray());
			Assert.True(File.Exists(path), $"Missing published artifact file: {relativePath}");
			Assert.Greater(new FileInfo(path).Length, 0, $"Published artifact file was empty: {relativePath}");
		}

		var smoke = RunProcess(
			Path.Combine(artifactRoot, "WpfPilot.Cli.exe"),
			artifactRoot,
			"processes",
			"--name",
			$"unlikely-wpfpilot-process-{Guid.NewGuid():N}");

		Assert.AreEqual(0, smoke.ExitCode, smoke.ToString());
		Assert.AreEqual(string.Empty, smoke.Stderr, smoke.ToString());
		using var json = JsonDocument.Parse(smoke.Stdout);
		Assert.True(json.RootElement.GetProperty("ok").GetBoolean(), smoke.ToString());
		Assert.AreEqual("processes", json.RootElement.GetProperty("command").GetString());
		Assert.AreEqual(0, json.RootElement.GetProperty("data").GetProperty("count").GetInt32());
		Assert.False(json.RootElement.GetProperty("data").TryGetProperty("processes", out _));
	}

	private static string PublishCliArtifact()
	{
		var root = FindRepoRoot();
		var outputRoot = Path.Combine(TestContext.CurrentContext.WorkDirectory, "packaging", Guid.NewGuid().ToString("N"));
		var buildOutputRoot = EnsureTrailingDirectorySeparator(Path.Combine(outputRoot, "build"));
		var artifactRoot = Path.Combine(outputRoot, "publish");
		var result = RunProcess(
			"dotnet",
			root,
			"publish",
			Path.Combine(root, "WpfPilot.Cli", "WpfPilot.Cli.csproj"),
			"--configuration",
			"Release",
			"--no-restore",
			"--output",
			artifactRoot,
			$"-p:OutputPath={buildOutputRoot}");

		Assert.AreEqual(0, result.ExitCode, result.ToString());
		Assert.True(Directory.Exists(artifactRoot), $"Publish output directory was not created: {artifactRoot}");
		return artifactRoot;
	}

	private static string EnsureTrailingDirectorySeparator(string path)
	{
		return path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? path : path + Path.DirectorySeparatorChar;
	}

	private static ProcessResult RunProcess(string fileName, string workingDirectory, params string[] args)
	{
		var startInfo = new ProcessStartInfo(fileName)
		{
			WorkingDirectory = workingDirectory,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		foreach (var arg in args)
			startInfo.ArgumentList.Add(arg);

		using var process = Process.Start(startInfo);
		Assert.IsNotNull(process);
		var stdout = process!.StandardOutput.ReadToEnd();
		var stderr = process.StandardError.ReadToEnd();
		if (!process.WaitForExit(60_000))
		{
			process.Kill(entireProcessTree: true);
			process.WaitForExit();
			Assert.Fail($"Process timed out: {fileName} {string.Join(" ", args)}");
		}

		return new ProcessResult(process.ExitCode, stdout, stderr);
	}

	private static string FindRepoRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, "WpfPilot.sln")))
				return directory.FullName;

			directory = directory.Parent;
		}

		throw new InvalidOperationException("Could not locate repository root from test output directory.");
	}

	private sealed record ProcessResult(int ExitCode, string Stdout, string Stderr)
	{
		public override string ToString()
		{
			return $"ExitCode={ExitCode}{Environment.NewLine}STDOUT:{Environment.NewLine}{Stdout}{Environment.NewLine}STDERR:{Environment.NewLine}{Stderr}";
		}
	}
}
