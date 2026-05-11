namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using static WpfPilot.Interop.NamedPipeServer;

internal static class KnownRoutedEventCommand
{
	public static void Process(Command command, Utility.WpfUtility.Tree.TreeItem appRoot)
	{
		var request = CommandValueReader.Read<KnownRoutedEventCommandRequest>(command.Value);
		var target = FocusCommand.ResolveTarget(command, appRoot);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		if (target is not UIElement uiElement)
			throw new InvalidOperationException("Routed events are only supported on UIElement targets.");

		var eventName = request.EventName;
		if (eventName != "Click" && eventName != "MouseDoubleClick")
			throw new InvalidOperationException($"Event `{eventName}` is not allow-listed.");

		var routedEvent = FindRoutedEvent(uiElement.GetType(), eventName);
		uiElement.RaiseEvent(CreateArgs(eventName, routedEvent, uiElement));
		command.Respond(StandardIpcResponse.Succeeded());
	}

	private static RoutedEventArgs CreateArgs(string eventName, RoutedEvent routedEvent, UIElement source)
	{
		if (eventName == "MouseDoubleClick")
		{
			return new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
			{
				RoutedEvent = routedEvent,
				Source = source,
			};
		}

		return new RoutedEventArgs(routedEvent, source);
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
