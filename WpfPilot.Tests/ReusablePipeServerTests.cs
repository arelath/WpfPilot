namespace WpfPilot.Tests;

using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using NUnit.Framework;
using WpfPilot.Interop;

[TestFixture]
public sealed class ReusablePipeServerTests
{
	[Test]
	public async Task HandlesSequentialClients()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);

		var firstTask = Task.Run(() => server.WaitForNextCommand());
		var firstResponseTask = SendCommandAsync(pipeName, new { Kind = "First" });
		var firstCommand = await firstTask;
		firstCommand!.Value.Respond(new { Value = "one" });
		var firstResponse = await firstResponseTask;

		var secondTask = Task.Run(() => server.WaitForNextCommand());
		var secondResponseTask = SendCommandAsync(pipeName, new { Kind = "Second" });
		var secondCommand = await secondTask;
		secondCommand!.Value.Respond(new { Value = "two" });
		var secondResponse = await secondResponseTask;

		Assert.AreEqual("First", firstCommand.Value.Value.Kind.ToString());
		Assert.AreEqual("one", firstResponse.Value.ToString());
		Assert.AreEqual("Second", secondCommand.Value.Value.Kind.ToString());
		Assert.AreEqual("two", secondResponse.Value.ToString());
	}

	[Test]
	public async Task DisconnectBeforeCommandReturnsNull()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);
		string? disconnectedConnectionId = null;
		server.ClientDisconnected += connectionId => disconnectedConnectionId = connectionId;

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
		{
			await Task.Run(() => client.Connect(5_000));
		}

		var command = await commandTask;

		Assert.IsNull(command);
		Assert.IsNotNull(disconnectedConnectionId);
	}

	[Test]
	public async Task ResponseUsesPackedLineFraming()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		var responseTask = SendCommandAsync(pipeName, new { Kind = "Frame" });
		var command = await commandTask;
		command!.Value.Respond(new { Answer = 42 });

		var response = await responseTask;

		Assert.AreEqual(42, (int) response.Answer);
	}

	[Test]
	public async Task CommandOnlyRespondsOnce()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		var responseTask = SendCommandAsync(pipeName, new { Kind = "Once" });
		var command = await commandTask;
		command!.Value.Respond(new { Value = "first" });
		command.Value.Respond(new { Value = "second" });

		var response = await responseTask;

		Assert.AreEqual("first", response.Value.ToString());
	}

	[Test]
	public async Task WaitingServerDoesNotReceiveCommandsWhileIdle()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		await Task.Delay(100);

		Assert.AreEqual(0, server.ReceivedCommandCount);

		using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
		{
			await Task.Run(() => client.Connect(5_000));
		}

		Assert.IsNull(await commandTask);
		Assert.AreEqual(0, server.ReceivedCommandCount);
		Assert.AreEqual(1, server.DisconnectedClientCount);
	}

	[Test]
	public async Task CommandCountDoesNotIncreaseAfterResponse()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		var responseTask = SendCommandAsync(pipeName, new { Kind = "Once" });
		var command = await commandTask;
		command!.Value.Respond(new { Value = "done" });

		await responseTask;
		await Task.Delay(100);

		Assert.AreEqual(1, server.ReceivedCommandCount);
	}

	private static async Task<dynamic> SendCommandAsync(string pipeName, object command)
	{
		using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);
		await Task.Run(() => client.Connect(5_000));

		var writer = new StreamWriter(client);
		await writer.WriteAsync(MessagePacker.Pack(command));
		await writer.WriteAsync('\n');
		await writer.FlushAsync();

		var reader = new StreamReader(client);
		var rawResponse = await reader.ReadLineAsync();
		return MessagePacker.Unpack(rawResponse!);
	}

	private static string CreatePipeName()
	{
		return $"wpfpilot-test-{Guid.NewGuid()}";
	}
}
