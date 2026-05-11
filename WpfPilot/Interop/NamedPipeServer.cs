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
			transmissionMode: PipeTransmissionMode.Byte);
	}

	public void Dispose()
	{
		Pipe.Dispose();
	}

	public Command WaitForNextCommand()
	{
		if (!Pipe.IsConnected)
			Pipe.WaitForConnection();

		var clientCommandFrame = MessagePacker.ReadFrame(Pipe);
		if (!clientCommandFrame.HasFrame)
			throw new EndOfStreamException("Failed to read command from pipe.");
		var clientCommand = clientCommandFrame.Message ??
			throw new InvalidDataException("Command frames cannot contain a null message.");
		var hasResponded = false;

		bool CheckHasResponded()
		{
			return hasResponded;
		}

		void Respond(object response)
		{
			if (hasResponded)
				return;
			MessagePacker.WriteFrame(Pipe, response);
			hasResponded = true;
		}

		return new Command
		{
			Value = clientCommand,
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
