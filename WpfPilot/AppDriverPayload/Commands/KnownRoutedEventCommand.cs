namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Reflection;
using System.Windows;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KnownRoutedEventCommand
{
	public static void Process(Command command, Utility.WpfUtility.Tree.TreeItem appRoot)
	{
		var target = FocusCommand.ResolveTarget(command, appRoot);
		if (target is null)
		{
			command.Respond(new { Value = "StaleElement" });
			return;
		}

		if (target is not UIElement uiElement)
			throw new InvalidOperationException("Routed events are only supported on UIElement targets.");

		var eventName = PropInfo.GetPropertyValue(command.Value, "EventName")?.ToString() ?? throw new ArgumentNullException("Missing EventName property.");
		if (eventName != "Click" && eventName != "MouseDoubleClick")
			throw new InvalidOperationException($"Event `{eventName}` is not allow-listed.");

		var routedEvent = FindRoutedEvent(uiElement.GetType(), eventName);
		uiElement.RaiseEvent(new RoutedEventArgs(routedEvent, uiElement));
		command.Respond(new { Success = true });
	}

	private static RoutedEvent FindRoutedEvent(Type targetType, string eventName)
	{
		for (var type = targetType; type is not null; type = type.BaseType)
		{
			var field = type.GetField($"{eventName}Event", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
			if (field?.GetValue(null) is RoutedEvent routedEvent)
				return routedEvent;
		}

		throw new InvalidOperationException($"Cannot find routed event `{eventName}`.");
	}
}
