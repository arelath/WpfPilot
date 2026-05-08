namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections.Generic;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StopSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StopSendingCommand requires a reusable session.");

		var subscriptionId = GetCommandValue(command.Value, "SubscriptionId")?.ToString() ?? throw new ArgumentNullException("Missing SubscriptionId property.");
		var stopped = session.StopSubscription(subscriptionId);
		command.Respond(new
		{
			SubscriptionId = subscriptionId,
			Status = stopped ? "stopped" : "unknown-subscription",
		});
	}

	private static object? GetCommandValue(object commandValue, string name)
	{
		if (commandValue is IDictionary<string, object> dictionary &&
			dictionary.TryGetValue(name, out var dictionaryValue))
		{
			return dictionaryValue;
		}

		return PropInfo.GetPropertyValue(commandValue, name);
	}
}
