namespace WpfPilot.Tests;

using NUnit.Framework;
using ManagedInjector = WpfPilot.Interop.Injector;
using NativeLauncherInjector = WpfPilot.Injector.Injector;

[TestFixture]
public sealed class InjectorArgumentTests
{
	[Test]
	public void ManagedInjectorKeepsNormalArgumentShape()
	{
		Assert.AreEqual("pipe?root?123", ManagedInjector.BuildInjectorArguments("pipe", "root", 123));
	}

	[Test]
	public void ManagedInjectorIncludesReusableCliModeWhenProvided()
	{
		Assert.AreEqual("pipe?root?123?mode=ReusableCli", ManagedInjector.BuildInjectorArguments("pipe", "root", 123, "mode=ReusableCli"));
	}

	[Test]
	public void NativeLauncherKeepsNormalPayloadArgumentShape()
	{
		Assert.AreEqual("pipe?root", NativeLauncherInjector.BuildPayloadArguments("pipe", "root"));
	}

	[Test]
	public void NativeLauncherIncludesReusableCliModeWhenProvided()
	{
		Assert.AreEqual("pipe?root?mode=ReusableCli", NativeLauncherInjector.BuildPayloadArguments("pipe", "root", "mode=ReusableCli"));
	}

	[Test]
	public void NativeLauncherPrefersFrameworkSpecificPayloadWhenPresent()
	{
		var payloadRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"wpfpilot-payload-test-{System.Guid.NewGuid():N}");
		var frameworkPayloadRoot = System.IO.Path.Combine(payloadRoot, "payloads", "netframework");
		System.IO.Directory.CreateDirectory(frameworkPayloadRoot);
		var payloadPath = System.IO.Path.Combine(frameworkPayloadRoot, "WpfPilot.dll");
		try
		{
			System.IO.File.WriteAllText(payloadPath, string.Empty);

			var resolved = NativeLauncherInjector.GetDllPaths("x86", payloadRoot, "netframework");

			Assert.AreEqual(payloadPath, resolved.Item3);
		}
		finally
		{
			System.IO.Directory.Delete(payloadRoot, recursive: true);
		}
	}

	[Test]
	public void NativeLauncherFallsBackToRootPayloadWhenFrameworkSpecificPayloadIsMissing()
	{
		var resolved = NativeLauncherInjector.GetDllPaths("x86", "root", "netframework");

		Assert.AreEqual(System.IO.Path.Combine("root", "WpfPilot.dll"), resolved.Item3);
	}

	[Test]
	public void ManagedInjectorPrefersContentFileLauncherWhenPresent()
	{
		var resolved = ManagedInjector.ResolveInjectorExe("x86", TestContext.CurrentContext.TestDirectory);

		StringAssert.Contains(@"contentFiles\any\any\WpfPilotResources\x86\WpfPilot.Injector.exe", resolved);
	}
}
