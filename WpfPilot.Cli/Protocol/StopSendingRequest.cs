namespace WpfPilot.Cli.Protocol;

using System.Collections.Generic;
using WpfPilot.AppDriverPayload.Commands;

public sealed record StopSendingRequest(string SubscriptionId)
{
	public Dictionary<string, object> ToCommand()
	{
		return new Dictionary<string, object>
		{
			["Kind"] = nameof(StopSendingCommand),
			["SubscriptionId"] = SubscriptionId,
		};
	}
}
