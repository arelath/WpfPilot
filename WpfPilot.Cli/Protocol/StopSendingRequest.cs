namespace WpfPilot.Cli.Protocol;

using System.Collections.Generic;
using WpfPilot.Contracts;

public sealed record StopSendingRequest(string SubscriptionId)
{
	public Dictionary<string, object> ToCommand()
	{
		return new StopSendingCommandRequest(SubscriptionId).ToDictionary();
	}
}
