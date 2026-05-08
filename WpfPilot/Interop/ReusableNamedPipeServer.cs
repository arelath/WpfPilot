namespace WpfPilot.Interop;

using System;
using System.IO;
using System.IO.Pipes;

internal sealed class ReusableNamedPipeServer : IDisposable
{
	public ReusableNamedPipeServer(string pipeName)
	{
		PipeName = pipeName ?? throw new ArgumentNullException(nameof(pipeName));
	}

	public void Dispose()
	{
		IsDisposed = true;
		ActivePipe?.Dispose();
	}

	public NamedPipeServer.Command? WaitForNextCommand()
	{
		if (IsDisposed)
			throw new ObjectDisposedException(nameof(ReusableNamedPipeServer));

		var pipe = CreatePipe();
		ActivePipe = pipe;
		pipe.WaitForConnection();

		var reader = new StreamReader(pipe);
		string? clientCommandString;
		try
		{
			clientCommandString = reader.ReadLine();
		}
		catch (IOException)
		{
			DisconnectedClientCount++;
			ClosePipe(pipe);
			return null;
		}

		if (clientCommandString == null)
		{
			DisconnectedClientCount++;
			ClosePipe(pipe);
			return null;
		}

		ReceivedCommandCount++;
		var hasResponded = false;

		bool CheckHasResponded()
		{
			return hasResponded;
		}

		void Respond(dynamic response)
		{
			if (hasResponded)
				return;

			var writer = new StreamWriter(pipe);
			var packedResponse = MessagePacker.Pack(response);
			writer.Write(packedResponse);
			writer.Write('\n');
			writer.Flush();
			hasResponded = true;
			ClosePipe(pipe);
		}

		return new NamedPipeServer.Command
		{
			Value = MessagePacker.Unpack(clientCommandString),
			Respond = Respond,
			CheckHasResponded = CheckHasResponded,
		};
	}

	private NamedPipeServerStream CreatePipe()
	{
		return new NamedPipeServerStream(
			pipeName: PipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			transmissionMode: PipeTransmissionMode.Message);
	}

	private void ClosePipe(NamedPipeServerStream pipe)
	{
		if (ReferenceEquals(ActivePipe, pipe))
			ActivePipe = null;

		pipe.Dispose();
	}

	private string PipeName { get; }
	private NamedPipeServerStream? ActivePipe { get; set; }
	private bool IsDisposed { get; set; }
	public int ReceivedCommandCount { get; private set; }
	public int DisconnectedClientCount { get; private set; }
}
