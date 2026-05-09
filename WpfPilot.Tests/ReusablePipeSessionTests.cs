namespace WpfPilot.Tests;

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.AppDriverPayload;
using WpfPilot.Interop;

[TestFixture]
public sealed class ReusablePipeSessionTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.ExampleApp/bin/x86/Release/net8.0-windows/WpfPilot.ExampleApp.exe";
		ExePath = System.IO.Path.GetFullPath(ExePath);
		Assert.True(System.IO.File.Exists(ExePath), $"Could not find ExampleApp at {ExePath}. Ensure the project has been compiled.");
	}

	[SetUp]
	public void ClearRegistry()
	{
		ReusablePipeSessionRegistry.ClearForTests();
	}

	[Test]
	public void StartupOptionsParseOneOffArguments()
	{
		var options = AppDriverPayloadStartupOptions.Parse(@"pipe-name?C:\app");

		Assert.AreEqual("pipe-name", options.PipeName);
		Assert.AreEqual(@"C:\app", options.DllPath);
		Assert.IsNull(options.Mode);
		Assert.False(options.IsReusableCliMode);
	}

	[Test]
	public void StartupOptionsParseReusableCliMode()
	{
		var options = AppDriverPayloadStartupOptions.Parse(@"pipe-name?C:\app?mode=ReusableCli");

		Assert.AreEqual("ReusableCli", options.Mode);
		Assert.True(options.IsReusableCliMode);
	}

	[Test]
	public void RegistryReturnsExistingSessionForSamePipeName()
	{
		var started = 0;
		using var startedEvent = new ManualResetEventSlim();

		var first = ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ =>
		{
			Interlocked.Increment(ref started);
			startedEvent.Set();
		});
		var second = ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ =>
		{
			Interlocked.Increment(ref started);
			startedEvent.Set();
		});

		Assert.True(startedEvent.Wait(5_000));
		Assert.AreSame(first, second);
		Assert.True(first.IsStarted);
		Assert.AreEqual(1, started);
	}

	[Test]
	public void RegistryCanLookupStartedSessionByPipeName()
	{
		var session = ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ => { });

		Assert.True(ReusablePipeSessionRegistry.TryGet("pipe-name", out var found));
		Assert.AreSame(session, found);
	}

	[Test]
	public void RegistryDoesNotCreateDuplicateSessionForSamePipeName()
	{
		ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ => { });
		ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ => { });

		Assert.AreEqual(1, ReusablePipeSessionRegistry.Count);
	}

	[Test]
	public void RegistryStartsOnlyOneSessionForConcurrentDuplicateRequests()
	{
		var started = 0;
		using var startedEvent = new ManualResetEventSlim();

		var tasks = Enumerable.Range(0, 20)
			.Select(_ => Task.Run(() => ReusablePipeSessionRegistry.GetOrStart("pipe-name", _ =>
			{
				Interlocked.Increment(ref started);
				startedEvent.Set();
			})))
			.ToArray();

		Task.WaitAll(tasks);

		Assert.True(startedEvent.Wait(5_000));
		Assert.AreEqual(1, tasks.Select(x => x.Result).Distinct().Count());
		Assert.AreEqual(1, started);
		Assert.AreEqual(1, ReusablePipeSessionRegistry.Count);
	}

	[Test]
	public void ReusableInjectionCanServeSequentialCliStyleConnections()
	{
		var process = Process.Start(new ProcessStartInfo(ExePath));
		Assert.IsNotNull(process);

		var pipeName = $"wpfpilot-reusable-test-{process!.Id}-{Guid.NewGuid()}";
		var options = new AppDriverOptions
		{
			OwnsProcess = false,
			PayloadStartupArguments = "mode=ReusableCli",
			PipeName = pipeName,
			ReusesPipe = true,
		};

		try
		{
			using (var first = AppConnection.CreateInjected(new WpfProcess(process), options))
			{
				Assert.AreEqual(pipeName, first.PipeName);
			}

			using (var second = AppConnection.CreateInjected(new WpfProcess(process), options))
			{
				Assert.AreEqual(pipeName, second.PipeName);
			}

			process.Refresh();
			Assert.False(process.HasExited);
		}
		finally
		{
			process!.Refresh();
			if (!process.HasExited)
			{
				process.Kill();
				process.WaitForExit();
			}
		}
	}

	private string ExePath { get; set; } = string.Empty;
}
