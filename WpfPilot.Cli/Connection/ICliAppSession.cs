namespace WpfPilot.Cli.Connection;

using System;
using System.Collections.Generic;
using WpfPilot.Cli.Targeting;

public interface ICliAppSession : IDisposable
{
	TargetInfo Target { get; }
	string PipeName { get; }
	dynamic Hello { get; }
	bool IsReusable { get; }

	dynamic Send(IReadOnlyDictionary<string, object> command, int timeoutMs);
}
