namespace WpfPilot.Tests;

using System;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Utility;

[TestFixture]
public sealed class ReflectionUtilityTests
{
	[Test]
	public void TestGetAndInvokeMethod()
	{
		var layEggMethod = ReflectionUtility.GetCandidateMethods(typeof(Mocks.Chicken), "LayEgg", InvokeCommand.InvokeCommandBindings, null);
		var flyMethod = ReflectionUtility.GetCandidateMethods(typeof(Mocks.Chicken), "Fly", InvokeCommand.InvokeCommandBindings, new object[0]);
		var nameMethod = ReflectionUtility.GetCandidateMethods(typeof(Mocks.Chicken), "Name", InvokeCommand.InvokeCommandBindings, new object[0]);

		Assert.IsNotEmpty(layEggMethod);
		Assert.IsNotEmpty(flyMethod);
		Assert.IsNotEmpty(nameMethod);

		var chicken = new Mocks.Chicken();
		Assert.DoesNotThrow(() => ReflectionUtility.FindAndInvokeBestMatch(layEggMethod, chicken, null));
	}

	[Test]
	public void TestMethodWithNullArgs()
	{
		string? nullString = null;

		var layEggMethod = ReflectionUtility.GetCandidateMethods(typeof(Mocks.Chicken), "NullParamsCheck", InvokeCommand.InvokeCommandBindings, new object[] { nullString!, "Hello world" });

		Assert.IsNotEmpty(layEggMethod);
	}

	[Test]
	public void NullDoesNotMatchNonNullableValueType()
	{
		var nonNullableMethods = ReflectionUtility.GetCandidateMethods(
			typeof(OverloadTarget),
			nameof(OverloadTarget.ValueOnly),
			InvokeCommand.InvokeCommandBindings,
			new object?[] { null });
		var nullableMethods = ReflectionUtility.GetCandidateMethods(
			typeof(OverloadTarget),
			nameof(OverloadTarget.NullableOnly),
			InvokeCommand.InvokeCommandBindings,
			new object?[] { null });
		var referenceMethods = ReflectionUtility.GetCandidateMethods(
			typeof(OverloadTarget),
			nameof(OverloadTarget.ReferenceOnly),
			InvokeCommand.InvokeCommandBindings,
			new object?[] { null });

		Assert.IsEmpty(nonNullableMethods);
		Assert.IsNotEmpty(nullableMethods);
		Assert.IsNotEmpty(referenceMethods);
	}

	[Test]
	public void ChoosesExactOverloadBeforeAssignableOverload()
	{
		var methods = ReflectionUtility.GetCandidateMethods(
			typeof(OverloadTarget),
			nameof(OverloadTarget.Pick),
			InvokeCommand.InvokeCommandBindings,
			new object?[] { "hello" });

		var result = ReflectionUtility.FindAndInvokeBestMatch(methods, new OverloadTarget(), new object?[] { "hello" });

		Assert.AreEqual("string", result);
	}

	[Test]
	public void TargetArgumentExceptionIsNotSwallowedAsOverloadMismatch()
	{
		var methods = ReflectionUtility.GetCandidateMethods(
			typeof(OverloadTarget),
			nameof(OverloadTarget.ThrowsArgumentException),
			InvokeCommand.InvokeCommandBindings,
			new object?[] { "hello" });

		var exception = Assert.Throws<ArgumentException>(() =>
			ReflectionUtility.FindAndInvokeBestMatch(methods, new OverloadTarget(), new object?[] { "hello" }));

		Assert.AreEqual("target exploded", exception!.Message);
	}

	private sealed class OverloadTarget
	{
		public string Pick(object value) => "object";

		public string Pick(string value) => "string";

		public string ValueOnly(int value) => value.ToString();

		public string NullableOnly(int? value) => value?.ToString() ?? "null";

		public string ReferenceOnly(string? value) => value ?? "null";

		public void ThrowsArgumentException(string value)
		{
			throw new ArgumentException("target exploded");
		}
	}
}
