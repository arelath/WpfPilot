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
	public void ManagedInjectorPrefersContentFileLauncherWhenPresent()
	{
		var resolved = ManagedInjector.ResolveInjectorExe("x86", TestContext.CurrentContext.TestDirectory);

		StringAssert.Contains(@"contentFiles\any\any\WpfPilotResources\x86\WpfPilot.Injector.exe", resolved);
	}
}
