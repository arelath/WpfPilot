namespace WpfPilot.Tests;

using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
using WpfPilot.Interop;

[TestFixture]
public sealed class CommandValueReaderTests
{
	[Test]
	public void ReadsDictionaryPayloadValues()
	{
		var payload = new Dictionary<string, object>
		{
			["Kind"] = "ClickCommand",
			["TargetId"] = "target-1",
			["TimeoutMs"] = 42,
			["AsSnapshot"] = true,
			["PropNames"] = new[] { "Name", "Text" },
		};

		Assert.AreEqual("ClickCommand", CommandValueReader.GetRequiredString(payload, "Kind"));
		Assert.AreEqual("target-1", CommandValueReader.GetOptionalString(payload, "TargetId"));
		Assert.AreEqual(42, CommandValueReader.GetInt32(payload, "TimeoutMs"));
		Assert.True(CommandValueReader.GetBoolean(payload, "AsSnapshot"));
		CollectionAssert.AreEqual(new[] { "Name", "Text" }, CommandValueReader.GetStringValues(payload, "PropNames").ToArray());
	}

	[Test]
	public void ReadsAnonymousObjectPayloadValues()
	{
		var payload = new
		{
			Kind = "ScreenshotCommand",
			Format = "png",
			PropNames = new[] { "Name" },
		};

		Assert.AreEqual("ScreenshotCommand", CommandValueReader.GetRequiredString(payload, "Kind"));
		Assert.AreEqual("png", CommandValueReader.GetRequiredString(payload, "Format"));
		CollectionAssert.AreEqual(new[] { "Name" }, CommandValueReader.GetStringValues(payload, "PropNames").ToArray());
	}

	[Test]
	public void ReadsExpandoObjectPayloadValues()
	{
		dynamic payload = new ExpandoObject();
		payload.Kind = "KeyPressCommand";
		payload.Keys = new[] { "A", "Enter" };

		object payloadObject = payload;
		Assert.AreEqual("KeyPressCommand", CommandValueReader.GetRequiredString(payloadObject, "Kind"));
		CollectionAssert.AreEqual(new[] { "A", "Enter" }, CommandValueReader.GetStringValues(payloadObject, "Keys").ToArray());
	}

	[Test]
	public void ReadsJObjectPayloadValues()
	{
		var payload = JObject.Parse(@"{ ""Kind"": ""SetPropertyCommand"", ""PropertyValue"": 123, ""Keys"": [""A"", ""B""] }");

		Assert.AreEqual("SetPropertyCommand", CommandValueReader.GetRequiredString(payload, "Kind"));
		Assert.AreEqual(123, CommandValueReader.GetInt32(payload, "PropertyValue"));
		CollectionAssert.AreEqual(new[] { "A", "B" }, CommandValueReader.GetStringValues(payload, "Keys").ToArray());
	}

	[Test]
	public void ReadsPayloadAfterMessagePackerRoundTrip()
	{
		var payload = new Dictionary<string, object>
		{
			["Kind"] = "ClickCommand",
			["TargetId"] = "target-1",
			["MouseButton"] = "Left",
		};

		var unpacked = MessagePacker.Unpack(MessagePacker.Pack(payload));

		Assert.AreEqual("ClickCommand", CommandValueReader.GetRequiredString(unpacked, "Kind"));
		Assert.AreEqual("target-1", CommandValueReader.GetRequiredString(unpacked, "TargetId"));
		Assert.AreEqual("Left", CommandValueReader.GetRequiredString(unpacked, "MouseButton"));
	}

	[Test]
	public void ReadsTypedRequestAfterMessagePackerRoundTrip()
	{
		var payload = new Dictionary<string, object>
		{
			[ProtocolConstants.Properties.Kind] = ProtocolConstants.Commands.Click,
			[ProtocolConstants.Properties.TargetId] = "target-1",
			[ProtocolConstants.Properties.MouseButton] = "Left",
			[ProtocolConstants.Properties.TimeoutMs] = 42,
		};

		var unpacked = MessagePacker.Unpack(MessagePacker.Pack(payload));
		var request = CommandValueReader.Read<ClickCommandRequest>(unpacked);

		Assert.AreEqual(ProtocolConstants.Commands.Click, request.Kind);
		Assert.AreEqual("target-1", request.TargetId);
		Assert.AreEqual("Left", request.MouseButton);
		Assert.AreEqual(42, request.TimeoutMs);
	}

	[Test]
	public void ReadsTypedRequestObjectAfterMessagePackerRoundTrip()
	{
		var unpacked = MessagePacker.Unpack(MessagePacker.Pack(new ClickCommandRequest("target-1", "Left", 42)));
		var request = CommandValueReader.Read<ClickCommandRequest>(unpacked);

		Assert.AreEqual(ProtocolConstants.Commands.Click, request.Kind);
		Assert.AreEqual("target-1", request.TargetId);
		Assert.AreEqual("Left", request.MouseButton);
		Assert.AreEqual(42, request.TimeoutMs);
	}

	[Test]
	public void MissingRequiredStringThrows()
	{
		var exception = Assert.Throws<System.ArgumentNullException>(() =>
			CommandValueReader.GetRequiredString(new Dictionary<string, object>(), "TargetId"));

		StringAssert.Contains("Missing TargetId property", exception!.ParamName);
	}
}
