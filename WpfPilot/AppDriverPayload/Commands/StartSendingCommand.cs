namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Collections.Generic;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class StartSendingCommand
{
	public static void Process(Command command, ReusablePipeSession? session)
	{
		if (session is null)
			throw new InvalidOperationException("StartSendingCommand requires a reusable session.");

		var streamKind = GetCommandValue(command.Value, "StreamKind")?.ToString() ?? throw new ArgumentNullException("Missing StreamKind property.");
		var subscription = session.StartSubscription(streamKind);
		command.Respond(new
		{
			SubscriptionId = subscription.SubscriptionId,
			StreamKind = subscription.Kind,
			Status = "started",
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
