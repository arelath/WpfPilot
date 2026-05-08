namespace WpfPilot.Interop;

using System;
using System.IO;

internal sealed class StreamWriteLock
{
	public bool TryWrite(StreamWriter writer, object message)
	{
		_ = writer ?? throw new ArgumentNullException(nameof(writer));
		_ = message ?? throw new ArgumentNullException(nameof(message));

		lock (Sync)
		{
			writer.Write(MessagePacker.Pack(message));
			writer.Write('\n');
			writer.Flush();
			return true;
		}
	}

	private object Sync { get; } = new object();
}
