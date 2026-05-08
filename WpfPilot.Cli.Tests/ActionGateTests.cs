namespace WpfPilot.Cli.Tests;

using NUnit.Framework;
using WpfPilot.Cli.Services;

[TestFixture]
public sealed class ActionGateTests
{
	[Test]
	public void AllowsNormalActionsWhenStrictModeIsDisabled()
	{
		Assert.DoesNotThrow(() => new ActionGate(_ => null).EnsureAllowed(new ActionGateOptions(
			AllowActions: false,
			AllowArbitraryInvoke: false,
			IsArbitraryInvoke: false)));
	}

	[Test]
	public void RequiresAllowActionsWhenStrictModeIsEnabled()
	{
		var exception = Assert.Throws<ActionGateException>(() => new ActionGate(_ => "1").EnsureAllowed(new ActionGateOptions(
			AllowActions: false,
			AllowArbitraryInvoke: false,
			IsArbitraryInvoke: false)));

		Assert.AreEqual("action-denied", exception!.Code);
		Assert.DoesNotThrow(() => new ActionGate(_ => "true").EnsureAllowed(new ActionGateOptions(
			AllowActions: true,
			AllowArbitraryInvoke: false,
			IsArbitraryInvoke: false)));
	}

	[Test]
	public void RequiresAllowArbitraryInvokeForArbitraryInvoke()
	{
		var exception = Assert.Throws<ActionGateException>(() => new ActionGate(_ => null).EnsureAllowed(new ActionGateOptions(
			AllowActions: false,
			AllowArbitraryInvoke: false,
			IsArbitraryInvoke: true)));

		Assert.AreEqual("arbitrary-invoke-denied", exception!.Code);
		Assert.DoesNotThrow(() => new ActionGate(_ => null).EnsureAllowed(new ActionGateOptions(
			AllowActions: false,
			AllowArbitraryInvoke: true,
			IsArbitraryInvoke: true)));
	}
}
