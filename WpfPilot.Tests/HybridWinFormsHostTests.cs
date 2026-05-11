namespace WpfPilot.Tests;

using System.IO;
using NUnit.Framework;
using WpfPilot.Tests.TestUtility;

[TestFixture]
public sealed class HybridWinFormsHostTests : AppTestBase
{
	[OneTimeSetUp]
	public override void Setup()
	{
		base.Setup();
		ExePath = $"../../../../../WpfPilot.ExampleApp/bin/{CurrentPlatform}/Debug/{CurrentFramework.GetVersion()}/WpfPilot.ExampleApp.exe";
		ExePath = Path.GetFullPath(ExePath);
		Assert.True(File.Exists(ExePath), $"Could not find ExampleApp at {ExePath}. Ensure the project has been compiled for Platform={CurrentPlatform}.");
	}

	[Test]
	public void PublicApiCanDriveWinFormsControlsHostedInsideWpfWindow()
	{
		using var appDriver = AppDriver.Launch(ExePath);
		var eventDisplay = appDriver.GetElement(x => x["Name"] == "EventDisplay", timeoutMs: 10_000);

		Assert.AreEqual("WindowsFormsHost", appDriver.GetElement(x => x["Name"] == "WinFormsHostIsland", timeoutMs: 10_000).TypeName);
		Assert.AreEqual("Panel", appDriver.GetElement(x => x["Name"] == "HostedWinFormsPanel").TypeName);

		appDriver.GetElement(x => x["Name"] == "HostedWinFormsButton")
			.Click();
		eventDisplay.Assert(x => x["Text"] == "HostedWinFormsButton_Click event triggered.");

		appDriver.GetElement(x => x["Name"] == "HostedWinFormsTextBox")
			.Type("hosted text")
			.Assert(x => x["Text"] == "hosted text");
		eventDisplay.Assert(x => x["Text"] == "HostedWinFormsTextBox_TextChanged: hosted text");

		appDriver.GetElement(x => x["Name"] == "HostedWinFormsCheckBox")
			.Check();
		eventDisplay.Assert(x => x["Text"] == "HostedWinFormsCheckBox_CheckedChanged: checked");

		AssertImage.IsValid(appDriver.GetElement(x => x["Name"] == "HostedWinFormsButton").Screenshot(ImageFormat.Png));
	}

	private string ExePath { get; set; } = string.Empty;
	private static string CurrentPlatform => System.Environment.Is64BitProcess ? "x64" : "x86";
}
