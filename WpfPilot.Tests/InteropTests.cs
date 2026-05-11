namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
using WpfPilot.Interop;

[TestFixture]
public sealed class InteropTests
{
	[Test]
	public void TestInteropPipe()
	{
		dynamic? response = null;
		var clientThread = new Thread(() =>
		{
			using var client = new NamedPipeClient(nameof(InteropTests), () => null, () => { });
			response = client.GetResponse(new { Command = "Ping\n123", TheInt = 1, TheDouble = 3.0 });
		});
		var serverThread = new Thread(() =>
		{
			while (true)
			{
				using var server = new NamedPipeServer(nameof(InteropTests));
				var command = server.WaitForNextCommand();
				dynamic value = command.Value;

				Assert.AreEqual(1, value.TheInt);
				Assert.AreEqual(typeof(int), value.TheInt.GetType()); // Type should not be converted to long.

				Assert.AreEqual(3.0, value.TheDouble);
				Assert.AreEqual(typeof(double), value.TheDouble.GetType());

				command.Respond(new { Result = "Pong\n456" });
			}
		});
		clientThread.IsBackground = true;
		serverThread.IsBackground = true;

		clientThread.Start();
		serverThread.Start();
		clientThread.Join();

		Assert.IsNotNull(response);
		Assert.AreEqual("Pong\n456", response!.Result);
	}

	[Test]
	public void NullErrorResponsePropertyDoesNotFailClient()
	{
		object?[] args = { StandardIpcResponse.Succeeded(), string.Empty };
		var isError = (bool) typeof(NamedPipeClient)
			.GetMethod("TryGetError", BindingFlags.NonPublic | BindingFlags.Static)!
			.Invoke(null, args)!;

		Assert.False(isError);
		Assert.AreEqual(string.Empty, args[1]);
	}

	[Test]
	public void TestSerializingObjectsWithPrivateConstructors()
	{
		Assert.DoesNotThrow(() =>
		{
			var packed = MessagePacker.Pack(ExampleClass.Create());
			var unpacked = MessagePacker.Unpack(packed);
			Assert.AreEqual(123, unpacked.Value);
		});
	}

	[Test]
	public void MessagePackerReadsCoreLibraryTypeNamesFromOtherRuntimes()
	{
		var packed = MessagePacker.Pack(new Dictionary<string, object>
		{
			["Kind"] = "HelloCommand",
			["TimeoutMs"] = 42,
		});
		var raw = InvokeMessagePackerString("Decompress", packed);
		var currentCoreLibraryName = typeof(object).Assembly.GetName().Name!;
		var foreignCoreLibraryName = currentCoreLibraryName == "mscorlib" ? "System.Private.CoreLib" : "mscorlib";
		var foreignPacked = InvokeMessagePackerBytes("Compress", raw.Replace(currentCoreLibraryName, foreignCoreLibraryName));

		var unpacked = MessagePacker.Unpack(foreignPacked);

		Assert.AreEqual("HelloCommand", CommandValueReader.GetRequiredString(unpacked, "Kind"));
		Assert.AreEqual(42, CommandValueReader.GetInt32(unpacked, "TimeoutMs"));
	}

	public class ExampleClass
	{
		public static ExampleClass Create()
		{
			return new ExampleClass(123);
		}

		private ExampleClass(int value)
		{
			Value = value;
		}

		public int Value { get; }
	}

	private static string InvokeMessagePackerString(string methodName, byte[] value)
	{
		return (string) typeof(MessagePacker)
			.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!
			.Invoke(null, new object[] { value })!;
	}

	private static byte[] InvokeMessagePackerBytes(string methodName, string value)
	{
		return (byte[]) typeof(MessagePacker)
			.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!
			.Invoke(null, new object[] { value })!;
	}
}
