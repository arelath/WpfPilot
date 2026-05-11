namespace WpfPilot.Interop;

using System;
using System.IO;
using System.IO.Pipes;

internal sealed class NamedPipeServer : IDisposable
{
	public NamedPipeServer(string pipeName)
	{
		Pipe = new NamedPipeServerStream(
			pipeName: pipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			transmissionMode: PipeTransmissionMode.Message);
	}

	public void Dispose()
	{
		Pipe.Dispose();
	}

	public Command WaitForNextCommand()
	{
		if (!Pipe.IsConnected)
			Pipe.WaitForConnection();

		var reader = new StreamReader(Pipe);
		var clientCommandString = reader.ReadLine();
		var hasResponded = false;

		bool CheckHasResponded()
		{
			return hasResponded;
		}

		void Respond(object response)
		{
			if (hasResponded)
				return;
			var writer = new StreamWriter(Pipe);
			var r = MessagePacker.Pack(response);
			writer.Write(r);
			writer.Write('\n');
			writer.Flush();
			hasResponded = true;
		}

		return new Command
		{
			Value = MessagePacker.Unpack(clientCommandString),
			Respond = Respond,
			CheckHasResponded = CheckHasResponded,
		};
	}

	public struct Command
	{
		public object Value { get; set; }
		public Action<object> Respond { get; set; }
		public Func<bool> CheckHasResponded { get; set; }
		public string? ConnectionId { get; set; }
		public Action? HoldConnectionOpen { get; set; }
		public Func<object, bool>? TrySend { get; set; }
	}

	private NamedPipeServerStream Pipe { get; }
}
