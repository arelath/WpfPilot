namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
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
		dynamic firstValue = firstCommand.Value.Value;
		dynamic secondValue = secondCommand.Value.Value;

		Assert.AreEqual("First", firstValue.Kind.ToString());
		Assert.AreEqual("one", firstResponse.Value.ToString());
		Assert.AreEqual("Second", secondValue.Kind.ToString());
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

	[Test]
	public async Task SerializesCommandResponsesAndStreamMessagesOnTheSameConnection()
	{
		var pipeName = CreatePipeName();
		using var server = new ReusableNamedPipeServer(pipeName);
		using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut);

		var commandTask = Task.Run(() => server.WaitForNextCommand());
		await Task.Run(() => client.Connect(5_000));
		var writer = new StreamWriter(client);
		await writer.WriteAsync(MessagePacker.Pack(new { Kind = "StartSendingCommand" }));
		await writer.WriteAsync('\n');
		await writer.FlushAsync();

		var command = await commandTask;
		Assert.IsNotNull(command);
		Assert.IsNotNull(command!.Value.TrySend);
		Assert.IsNotNull(command.Value.HoldConnectionOpen);
		command.Value.HoldConnectionOpen!();

		var reader = new StreamReader(client);
		var readTask = Task.Run(async () =>
		{
			var values = new List<string>();
			for (var i = 0; i < 26; i++)
				values.Add(await ReadLineWithTimeout(reader));

			return values;
		});
		var streamWrites = Enumerable.Range(0, 25)
			.Select(i => Task.Run(() => command.Value.TrySend!(new { Kind = "event-log", Index = i })))
			.ToArray();
		var responseWrite = Task.Run(() => command.Value.Respond(new { Status = "started" }));
		await Task.WhenAll(streamWrites.Cast<Task>().Concat(new[] { responseWrite }));

		Assert.That(streamWrites.Select(x => x.Result), Is.All.True);

		var lines = await readTask;

		var decoded = lines.Select(MessagePacker.Unpack).ToArray();
		Assert.AreEqual(1, decoded.Count(x => HasValue(x, "Status", "started")));
		Assert.AreEqual(25, decoded.Count(x => HasValue(x, "Kind", "event-log")));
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

	private static async Task<string> ReadLineWithTimeout(StreamReader reader)
	{
		var readTask = reader.ReadLineAsync();
		var completedTask = await Task.WhenAny(readTask, Task.Delay(5_000));
		if (completedTask != readTask)
			Assert.Fail("Timed out reading a packed pipe response.");

		var line = await readTask;
		Assert.IsNotNull(line);
		return line!;
	}

	private static bool HasValue(dynamic value, string propertyName, string expected)
	{
		try
		{
			if (value is Newtonsoft.Json.Linq.JObject jObject &&
				jObject.TryGetValue(propertyName, StringComparison.Ordinal, out var token))
			{
				return string.Equals(token?.ToString(), expected, StringComparison.Ordinal);
			}

			var actual = WpfPilot.Utility.WpfUtility.PropInfo.GetPropertyValue(value, propertyName)?.ToString();
			return string.Equals(actual, expected, StringComparison.Ordinal);
		}
		catch
		{
			return false;
		}
	}

	private static string CreatePipeName()
	{
		return $"wpfpilot-test-{Guid.NewGuid()}";
	}
}
