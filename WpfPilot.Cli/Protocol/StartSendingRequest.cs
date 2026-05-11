namespace WpfPilot.Cli.Protocol;

using System.Collections.Generic;
using WpfPilot.Contracts;

public sealed record StartSendingRequest(
	string StreamKind,
	int IntervalMs,
	IReadOnlyList<string> PropertyNames,
	string ImageFormat,
	string? TargetId)
{
	public Dictionary<string, object> ToCommand()
	{
		return new StartSendingCommandRequest(StreamKind, IntervalMs, PropertyNames, ImageFormat, TargetId).ToDictionary();
	}
}
