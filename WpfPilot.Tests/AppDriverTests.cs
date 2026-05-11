namespace WpfPilot.Tests;

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot;
using WpfPilot.ExampleApp;
using WpfPilot.Interop;
using WpfPilot.Tests.TestUtility;
using WpfPilot.Utility.WpfUtility;

[TestFixture]
public sealed class AppDriverTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.ExampleApp/bin/x64/Debug/{CurrentFramework.GetVersion()}/WpfPilot.ExampleApp.exe";
		ExePath = Path.GetFullPath(ExePath);
		Assert.True(File.Exists(ExePath), $"Could not find ExampleApp at {ExePath}. Ensure the project has been compiled.");
	}

	[Test]
	public void TestLaunchOptions()
	{
		var appDriverLaunch = AppDriver.Launch(ExePath);
		AssertProcessIsRunning(appDriverLaunch.Process);
		DisposeAndWaitForExit(appDriverLaunch);

		var appDriverLaunchWithArgs = AppDriver.Launch(ExePath, args: @"/debugmode /logpath c:\temp");
		AssertProcessIsRunning(appDriverLaunchWithArgs.Process);
		DisposeAndWaitForExit(appDriverLaunchWithArgs);

		var processStartInfo1 = new ProcessStartInfo(ExePath);
		var process1 = Process.Start(processStartInfo1);
		var appDriverAttachById = AppDriver.AttachTo(process1!.Id);
		AssertProcessIsRunning(process1);
		DisposeAndWaitForExit(appDriverAttachById);

		WaitUntil(() => Process.GetProcessesByName("WpfPilot.ExampleApp").Length == 0);
		var processStartInfo2 = new ProcessStartInfo(ExePath);
		var process2 = Process.Start(processStartInfo2);
		var appDriverAttachByName = AppDriver.AttachTo(process2!.ProcessName);
		Assert.AreEqual(process2.Id, appDriverAttachByName.Process.Id);
		DisposeAndWaitForExit(appDriverAttachByName);
	}

	[Test]
	public void TestLaunchDuringSplashScreenStartup()
	{
		using var appDriver = AppDriver.Launch(ExePath, "--splash-screen --splash-screen-delay-ms 5000");
		Assert.DoesNotThrow(() => appDriver.GetElement(x => x["Name"] == "HelloWorldButton", timeoutMs: 10_000));
	}

	[Test]
	public void NonOwningAppConnectionDisposeDoesNotKillTargetProcess()
	{
		var process = Process.Start(new ProcessStartInfo(ExePath));
		Assert.IsNotNull(process);

		try
		{
			var options = new AppDriverOptions
			{
				OwnsProcess = false,
				PipeName = $"non-owning-{process!.Id}-{Guid.NewGuid()}",
				ReusesPipe = true,
			};

			using (var connection = AppConnection.CreateInjected(new WpfProcess(process), options))
			{
				Assert.False(connection.OwnsProcess);
				Assert.True(connection.ReusesPipe);
				Assert.AreEqual(options.PipeName, connection.PipeName);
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

	[Test]
	public void TestPublicInterface()
	{
		using var appDriver = AppDriver.Launch(ExePath);

		// Test `GetElement` method.
		Assert.DoesNotThrow(() => appDriver.GetElement(x => x["Name"] == "EventDisplay"));
		Assert.Throws<TimeoutException>(() => appDriver.GetElement(x => x["Name"] == "NonExistentElement", timeoutMs: 250));

		// Test `GetElements` method.
		var listBoxItems = appDriver.GetElements(x => x["Name"].StartsWith("ListBoxItem"));
		Assert.AreEqual(3, listBoxItems.Count);
		listBoxItems.First().Assert(x => x["Name"] == "ListBoxItem1");
		listBoxItems.Last().Assert(x => x["Name"] == "ListBoxItem3");

		// Test valid `RunCode` method calls.
		var addIntResult = appDriver.RunCode(_ => ExampleStaticClass.AddInt(1, 2));
		Assert.AreEqual(3, addIntResult);

		var addNullableIntResult = appDriver.RunCode(_ => ExampleStaticClass.AddNullableInt(null, 2));
		Assert.AreEqual(2, addNullableIntResult);

		var addStringResult = appDriver.RunCode(_ => typeof(ExampleStaticClass).Invoke<string>("AddString", "Hello", "World"));
		Assert.AreEqual("HelloWorld", addStringResult);

		var supportsEvalExpressions = appDriver.RunCode(_ => typeof(ExampleStaticClass).Invoke<bool>("AddUserToDatabase", new ExampleStaticClass.User(), 123));
		Assert.IsTrue(supportsEvalExpressions);

		if (CurrentFramework.GetVersion() != "net461" && CurrentFramework.GetVersion() != "netcoreapp3.1") // This Invoke<dynamic> and Invoke<object> is only supported in .NET 5+
		{
			var dynamicThingResult = appDriver.RunCode(_ => typeof(ExampleStaticClass).Invoke<dynamic>("GetDynamicThing"));
			Assert.AreEqual("John", PropInfo.GetPropertyValue(dynamicThingResult, "FirstName"));
			Assert.AreEqual("Doe", PropInfo.GetPropertyValue(dynamicThingResult, "LastName"));
		}

		// Test `Screenshot` methods.
		AssertImage.IsValid(appDriver.Screenshot());
		AssertImage.IsValid(appDriver.Screenshot(ImageFormat.Jpeg));
		AssertImage.IsValid(appDriver.Screenshot(ImageFormat.Png));
		AssertImage.IsValid(appDriver.Screenshot(ImageFormat.Bmp));
		AssertImage.IsValid(appDriver.Screenshot(ImageFormat.Gif));

		appDriver.Screenshot($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.png");
		appDriver.Screenshot($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.jpg");
		appDriver.Screenshot($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.jpeg");
		appDriver.Screenshot($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.bmp");
		appDriver.Screenshot($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.gif");

		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.png");
		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.jpg");
		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.jpeg");
		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.bmp");
		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Screenshot.gif");

		// Test `Record` method.
		var recording = AppDriver.Record($@"%TEMP%\{nameof(AppDriverTests)}.Record.mp4");
		Task.Delay(5000).Wait(); // Let the recording run for 5 seconds.
		recording.Dispose();
		AssertImage.ExistsAndCleanup($@"%TEMP%\{nameof(AppDriverTests)}.Record.mp4");
	}

	[Test]
	public void PublicApiCanDriveNativeMessageBox()
	{
		using var appDriver = AppDriver.Launch(ExePath);

		appDriver.GetElement(x => x["Name"] == "OpenMessageBoxButton", timeoutMs: 10_000)
			.Click();

		appDriver.GetElement(x => x.TypeName == "Dialog" && x["Text"] == "A caption.", timeoutMs: 10_000);
		appDriver.GetElement(x => x.TypeName == "TextBlock" && x["Text"] == "Sample Message Box Text", timeoutMs: 10_000);

		appDriver.GetElement(x => x.TypeName == "Button" && x["Text"].Contains("Yes"), timeoutMs: 10_000)
			.Click();

		appDriver.GetElement(x => x["Name"] == "EventDisplay" && x["Text"] == "Chose Yes.", timeoutMs: 10_000);
	}

	[Test]
	public void PublicApiCanScreenshotNativeMessageBoxAndChooseNo()
	{
		using var appDriver = AppDriver.Launch(ExePath);

		appDriver.GetElement(x => x["Name"] == "OpenMessageBoxButton", timeoutMs: 10_000)
			.Click();

		var dialog = appDriver.GetElement(x => x.TypeName == "Dialog" && x["Text"] == "A caption.", timeoutMs: 10_000);
		AssertImage.IsValid(dialog.Screenshot(ImageFormat.Png));

		appDriver.GetElement(x => x.TypeName == "Button" && x["Text"].Contains("No"), timeoutMs: 10_000)
			.Click();

		appDriver.GetElement(x => x["Name"] == "EventDisplay" && x["Text"] == "Chose No.", timeoutMs: 10_000);
	}

	[Test]
	public void PublicApiCanHandleOpenFileDialog()
	{
		var filePath = Path.GetTempFileName();
		try
		{
			using var appDriver = AppDriver.Launch(ExePath);

			appDriver.GetElement(x => x["Name"] == "OpenFileDialogButton", timeoutMs: 10_000)
				.Click();

			appDriver.HandleFileDialog(filePath);

			var fileName = Path.GetFileName(filePath);
			appDriver.GetElement(x => x["Name"] == "EventDisplay" && x["Text"] == $"Opened file: {fileName}", timeoutMs: 10_000);
		}
		finally
		{
			File.Delete(filePath);
		}
	}

	[Test]
	public void PublicApiCanCancelOpenFileDialog()
	{
		using var appDriver = AppDriver.Launch(ExePath);

		appDriver.GetElement(x => x["Name"] == "OpenFileDialogButton", timeoutMs: 10_000)
			.Click();

		appDriver.CancelDialog();

		appDriver.GetElement(x => x["Name"] == "EventDisplay" && x["Text"] == "Open file dialog canceled.", timeoutMs: 10_000);
	}

	private static void WaitUntil(Func<bool> condition, int timeoutMs = 10000)
	{
		var stopwatch = Stopwatch.StartNew();
		while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
			Task.Delay(100).GetAwaiter().GetResult();
	}

	private static void DisposeAndWaitForExit(AppDriver appDriver)
	{
		var process = appDriver.Process;
		appDriver.Dispose();
		WaitUntil(() => HasExited(process));
		Assert.True(HasExited(process), $"Expected process {process.Id} to exit.");
	}

	private static void AssertProcessIsRunning(Process process)
	{
		Assert.False(HasExited(process), $"Expected process {process.Id} to be running.");
	}

	private static bool HasExited(Process process)
	{
		try
		{
			process.Refresh();
			return process.HasExited;
		}
		catch (InvalidOperationException)
		{
			return true;
		}
	}

	public string ExePath { get; private set; } = "";
}
