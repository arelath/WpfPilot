namespace WpfPilot.Interop;

using System;
using System.IO;

internal sealed class StreamWriteLock
{
	public bool TryWrite(Stream stream, object message)
	{
		_ = stream ?? throw new ArgumentNullException(nameof(stream));
		_ = message ?? throw new ArgumentNullException(nameof(message));

		lock (Sync)
		{
			MessagePacker.WriteFrame(stream, message);
			return true;
		}
	}

	private object Sync { get; } = new object();
}
