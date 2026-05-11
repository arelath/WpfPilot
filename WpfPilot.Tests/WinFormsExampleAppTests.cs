namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot;
using WpfPilot.Tests.TestUtility;

[TestFixture]
public sealed class WinFormsExampleAppTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.WinFormsExampleApp/bin/{CurrentPlatform}/Debug/{CurrentFramework.GetVersion()}/WpfPilot.WinFormsExampleApp.exe";
		ExePath = Path.GetFullPath(ExePath);
		Assert.True(File.Exists(ExePath), $"Could not find WinFormsExampleApp at {ExePath}. Ensure the project has been compiled for Platform={CurrentPlatform}.");
	}

	[Test]
	public void PublicApiCanDrivePureWinFormsApplication()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		try
		{
			WaitUntil(() => HasWindow(process!), timeoutMs: 10_000);
			AssertPureWinFormsProcess(process!);

			using var appDriver = AppDriver.AttachTo(process!.Id);

			Assert.AreEqual("MainForm", appDriver.GetElement(x => x["Name"] == "MainForm", timeoutMs: 10_000).TypeName);

			var status = appDriver.GetElement(x => x["Name"] == "StatusLabel");
			appDriver.GetElement(x => x["Name"] == "SubmitButton")
				.Click();
			status.Assert(x => x["Text"] == "SubmitButton_Click event triggered.");

			appDriver.GetElement(x => x["Name"] == "InputTextBox")
				.Type("typed");
			status.Assert(x => x["Text"] == "InputTextBox_TextChanged: typed");

			appDriver.GetElement(x => x["Name"] == "AgreeCheckBox")
				.Check();
			status.Assert(x => x["Text"] == "AgreeCheckBox_CheckedChanged: checked");

			AssertImage.IsValid(appDriver.GetElement(x => x["Name"] == "SubmitButton").Screenshot(ImageFormat.Png));
		}
		finally
		{
			KillIfRunning(process);
		}
	}

	[Test]
	public void PublicApiCanDiscoverAndDriveMultipleWinFormsWindows()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		try
		{
			WaitUntil(() => HasWindow(process!), timeoutMs: 10_000);
			AssertPureWinFormsProcess(process!);

			using var appDriver = AppDriver.AttachTo(process!.Id);
			appDriver.GetElement(x => x["Name"] == "OpenModelessWindowsButton", timeoutMs: 10_000)
				.Click();

			var secondaryWindows = appDriver.GetElements(x => x["Name"].StartsWith("SecondaryForm"), timeoutMs: 10_000);
			Assert.AreEqual(2, secondaryWindows.Count);

			appDriver.GetElement(x => x["Name"] == "SecondaryButtonTwo")
				.Click();
			appDriver.GetElement(x => x["Name"] == "SecondaryStatusTwo")
				.Assert(x => x["Text"] == "SecondaryFormTwo button clicked.");
			appDriver.GetElement(x => x["Name"] == "StatusLabel")
				.Assert(x => x["Text"] == "SecondaryFormTwo button clicked.");
		}
		finally
		{
			KillIfRunning(process);
		}
	}

	[Test]
	public void PublicApiCanDiscoverAndDriveModalWinFormsDialog()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		try
		{
			WaitUntil(() => HasWindow(process!), timeoutMs: 10_000);
			AssertPureWinFormsProcess(process!);

			using var appDriver = AppDriver.AttachTo(process!.Id);
			appDriver.GetElement(x => x["Name"] == "OpenModalDialogButton", timeoutMs: 10_000)
				.Click();

			Assert.AreEqual("ModalDialogForm", appDriver.GetElement(x => x["Name"] == "ModalDialogForm", timeoutMs: 10_000).TypeName);
			appDriver.GetElement(x => x["Name"] == "ModalInputTextBox")
				.Type("modal text");
			appDriver.GetElement(x => x["Name"] == "ModalOkButton")
				.Click();

			appDriver.GetElement(x => x["Name"] == "StatusLabel")
				.Assert(x => x["Text"] == "ModalDialog accepted: modal text");
			Assert.Throws<TimeoutException>(() => appDriver.GetElement(x => x["Name"] == "ModalDialogForm", timeoutMs: 500));
		}
		finally
		{
			KillIfRunning(process);
		}
	}

	[Test]
	public void PublicApiCanHandleWinFormsOpenFileDialog()
	{
		var filePath = Path.GetTempFileName();
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		try
		{
			WaitUntil(() => HasWindow(process!), timeoutMs: 10_000);
			AssertPureWinFormsProcess(process!);

			using var appDriver = AppDriver.AttachTo(process!.Id);
			appDriver.GetElement(x => x["Name"] == "OpenFileDialogButton", timeoutMs: 10_000)
				.Click();

			appDriver.HandleFileDialog(filePath);

			var fileName = Path.GetFileName(filePath);
			appDriver.GetElement(x => x["Name"] == "StatusLabel" && x["Text"] == $"Opened file: {fileName}", timeoutMs: 10_000);
		}
		finally
		{
			File.Delete(filePath);
			KillIfRunning(process);
		}
	}

	[Test]
	public void PublicApiCanCancelWinFormsOpenFileDialog()
	{
		var process = Process.Start(CreateStartInfo());
		Assert.IsNotNull(process);

		try
		{
			WaitUntil(() => HasWindow(process!), timeoutMs: 10_000);
			AssertPureWinFormsProcess(process!);

			using var appDriver = AppDriver.AttachTo(process!.Id);
			appDriver.GetElement(x => x["Name"] == "OpenFileDialogButton", timeoutMs: 10_000)
				.Click();

			appDriver.CancelDialog();

			appDriver.GetElement(x => x["Name"] == "StatusLabel" && x["Text"] == "Open file dialog canceled.", timeoutMs: 10_000);
		}
		finally
		{
			KillIfRunning(process);
		}
	}

	private static void AssertPureWinFormsProcess(Process process)
	{
		var modules = GetModuleNames(process);

		Assert.True(modules.Contains("System.Windows.Forms.dll"), "The pure WinForms example app did not load System.Windows.Forms.");
		Assert.False(modules.Contains("PresentationFramework.dll"), "The pure WinForms example app loaded PresentationFramework before WpfPilot attached.");
		Assert.False(modules.Contains("WindowsFormsIntegration.dll"), "The pure WinForms example app loaded WindowsFormsIntegration before WpfPilot attached.");
	}

	private static HashSet<string> GetModuleNames(Process process)
	{
		Exception? lastException = null;
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.ElapsedMilliseconds < 10_000)
		{
			try
			{
				process.Refresh();
				return new HashSet<string>(process.Modules.Cast<ProcessModule>()
					.Select(module => Path.GetFileName(module.ModuleName))
					.Where(moduleName => !string.IsNullOrEmpty(moduleName))
					.Select(moduleName => moduleName!), StringComparer.OrdinalIgnoreCase);
			}
			catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
			{
				lastException = ex;
				Task.Delay(100).GetAwaiter().GetResult();
			}
		}

		throw new InvalidOperationException($"Could not read process modules for process {process.Id}.", lastException);
	}

	private static void WaitUntil(Func<bool> condition, int timeoutMs)
	{
		var stopwatch = Stopwatch.StartNew();
		while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
			Task.Delay(100).GetAwaiter().GetResult();

		Assert.True(condition(), "Timed out waiting for the WinForms example app to start.");
	}

	private static bool HasWindow(Process process)
	{
		try
		{
			process.Refresh();
			return !process.HasExited && process.MainWindowHandle != IntPtr.Zero;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private static void KillIfRunning(Process? process)
	{
		if (process is null)
			return;

		process.Refresh();
		if (!process.HasExited)
		{
			process.Kill();
			process.WaitForExit();
		}
	}

	private ProcessStartInfo CreateStartInfo()
	{
		var startInfo = new ProcessStartInfo(ExePath);
		if (CurrentPlatform == "x86")
		{
			var x86DotnetRoot = GetX86DotnetRoot();
			if (x86DotnetRoot is not null)
			{
				startInfo.Environment["DOTNET_ROOT"] = x86DotnetRoot;
				startInfo.Environment["DOTNET_ROOT_X86"] = x86DotnetRoot;
				startInfo.Environment["DOTNET_ROOT(x86)"] = x86DotnetRoot;
			}
		}

		return startInfo;
	}

	private static string? GetX86DotnetRoot()
	{
		var root = Environment.GetEnvironmentVariable("DOTNET_ROOT_X86") ??
			Environment.GetEnvironmentVariable("DOTNET_ROOT(x86)") ??
			@"C:\Program Files (x86)\dotnet\";

		return Directory.Exists(root) ? root : null;
	}

	private string ExePath { get; set; } = string.Empty;
	private static string CurrentPlatform => Environment.Is64BitProcess ? "x64" : "x86";
}
