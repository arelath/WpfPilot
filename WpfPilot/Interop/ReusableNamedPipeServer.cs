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
		CloseActivePipe(clientDisconnected: true);
	}

	public NamedPipeServer.Command? WaitForNextCommand()
	{
		if (IsDisposed)
			throw new ObjectDisposedException(nameof(ReusableNamedPipeServer));

		var pipe = GetConnectedPipe();

		MessagePacker.MessageFrame clientCommandFrame;
		try
		{
			clientCommandFrame = MessagePacker.ReadFrame(pipe);
		}
		catch (IOException)
		{
			HandleDisconnectedClient(pipe);
			return null;
		}
		catch (ObjectDisposedException)
		{
			HandleDisconnectedClient(pipe);
			return null;
		}

		if (!clientCommandFrame.HasFrame || clientCommandFrame.Message is null)
		{
			HandleDisconnectedClient(pipe);
			return null;
		}

		ReceivedCommandCount++;
		var hasResponded = false;
		var keepConnectionOpen = false;
		var connectionId = ActiveConnectionId;

		bool CheckHasResponded()
		{
			return hasResponded;
		}

		void HoldConnectionOpen()
		{
			keepConnectionOpen = true;
		}

		void Respond(object response)
		{
			if (hasResponded)
				return;

			TrySend(response);
			hasResponded = true;
			if (!keepConnectionOpen)
				ClosePipe(pipe, clientDisconnected: false);
		}

		bool TrySend(object response)
		{
			var writeLock = ActiveWriteLock;
			if (writeLock is null || !ReferenceEquals(ActivePipe, pipe))
				return false;

			try
			{
				return writeLock.TryWrite(pipe, response);
			}
			catch (IOException)
			{
				HandleDisconnectedClient(pipe);
				return false;
			}
			catch (ObjectDisposedException)
			{
				HandleDisconnectedClient(pipe);
				return false;
			}
		}

		return new NamedPipeServer.Command
		{
			Value = clientCommandFrame.Message,
			Respond = Respond,
			CheckHasResponded = CheckHasResponded,
			ConnectionId = connectionId,
			HoldConnectionOpen = HoldConnectionOpen,
			TrySend = TrySend,
		};
	}

	public event Action<string>? ClientDisconnected;

	private NamedPipeServerStream CreatePipe()
	{
		return new NamedPipeServerStream(
			pipeName: PipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			transmissionMode: PipeTransmissionMode.Byte,
			options: PipeOptions.Asynchronous);
	}

	private NamedPipeServerStream GetConnectedPipe()
	{
		if (ActivePipe is not null && ActivePipe.IsConnected)
			return ActivePipe;

		var pipe = CreatePipe();
		ActivePipe = pipe;
		ActiveWriteLock = new StreamWriteLock();
		ActiveConnectionId = Guid.NewGuid().ToString("N");
		pipe.WaitForConnection();
		return pipe;
	}

	private void HandleDisconnectedClient(NamedPipeServerStream pipe)
	{
		DisconnectedClientCount++;
		ClosePipe(pipe, clientDisconnected: true);
	}

	private void CloseActivePipe(bool clientDisconnected)
	{
		if (ActivePipe is not null)
			ClosePipe(ActivePipe, clientDisconnected);
	}

	private void ClosePipe(NamedPipeServerStream pipe, bool clientDisconnected)
	{
		var connectionId = ActiveConnectionId;
		if (ReferenceEquals(ActivePipe, pipe))
		{
			ActivePipe = null;
			ActiveWriteLock = null;
			ActiveConnectionId = null;
		}

		pipe.Dispose();
		if (clientDisconnected && !string.IsNullOrEmpty(connectionId))
			ClientDisconnected?.Invoke(connectionId);
	}

	private string PipeName { get; }
	private NamedPipeServerStream? ActivePipe { get; set; }
	private StreamWriteLock? ActiveWriteLock { get; set; }
	private string? ActiveConnectionId { get; set; }
	private bool IsDisposed { get; set; }
	public int ReceivedCommandCount { get; private set; }
	public int DisconnectedClientCount { get; private set; }
}
