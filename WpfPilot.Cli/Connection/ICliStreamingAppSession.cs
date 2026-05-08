namespace WpfPilot.Cli.Connection;

using System;
using System.Collections.Generic;

public interface ICliStreamingAppSession : ICliAppSession
{
	ICliStreamConnection StartStream(IReadOnlyDictionary<string, object> command, int timeoutMs);
}

public interface ICliStreamConnection : IDisposable
{
	dynamic InitialResponse { get; }
	dynamic? ReadNext(int timeoutMs);
	dynamic? Stop(string subscriptionId, int timeoutMs);
}
