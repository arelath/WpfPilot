namespace WpfPilot.Cli.Protocol;

using System.Collections.Generic;
using WpfPilot.AppDriverPayload.Commands;

public sealed record StartSendingRequest(
	string StreamKind,
	int IntervalMs,
	IReadOnlyList<string> PropertyNames,
	string ImageFormat,
	string? TargetId)
{
	public Dictionary<string, object> ToCommand()
	{
		var command = new Dictionary<string, object>
		{
			["Kind"] = nameof(StartSendingCommand),
			["StreamKind"] = StreamKind,
			["IntervalMs"] = IntervalMs,
			["PropNames"] = PropertyNames,
			["Format"] = ImageFormat,
		};

		if (!string.IsNullOrWhiteSpace(TargetId))
			command["TargetId"] = TargetId!;

		return command;
	}
}
