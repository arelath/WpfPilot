namespace WpfPilot.Contracts;

using System.Collections.Generic;

public abstract record IpcCommand(string Kind, int? TimeoutMs = null);

public abstract record TargetedIpcCommand(string Kind, string TargetId, int? TimeoutMs = null)
	: IpcCommand(Kind, TimeoutMs);

public sealed record ClickCommandRequest(string TargetId, string MouseButton, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.Click, TargetId, TimeoutMs);

public sealed record FindElementCommandRequest(
	IReadOnlyList<string>? PropNames,
	object MatcherCode,
	int MaxMatches = 1,
	int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.FindElement, TimeoutMs);

public sealed record FocusCommandRequest(string TargetId, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.Focus, TargetId, TimeoutMs);

public sealed record GetVisualTreeCommandRequest(
	IReadOnlyList<string>? PropNames = null,
	bool AsSnapshot = false,
	int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.GetVisualTree, TimeoutMs);

public sealed record HelloCommandRequest(int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.Hello, TimeoutMs);

public sealed record InvokeCommandRequest(string TargetId, object Code, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.Invoke, TargetId, TimeoutMs);

public sealed record KeyPressCommandRequest(object Keys, int DelayMs = 50, int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.KeyPress, TimeoutMs);

public sealed record KnownOperationCommandRequest(string TargetId, string Operation, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.KnownOperation, TargetId, TimeoutMs);

public sealed record KnownRoutedEventCommandRequest(string TargetId, string EventName, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.KnownRoutedEvent, TargetId, TimeoutMs);

public sealed record PingCommandRequest(int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.Ping, TimeoutMs);

public sealed record PipeStatusCommandRequest(int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.PipeStatus, TimeoutMs);

public sealed record RaiseEventCommandRequest(string TargetId, object GetRoutedEventArgs, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.RaiseEvent, TargetId, TimeoutMs);

public sealed record ScreenshotCommandRequest(string Format, string? TargetId = null, int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.Screenshot, TimeoutMs);

public sealed record SetPropertyCommandRequest(string TargetId, string PropertyName, object? PropertyValue, int? TimeoutMs = null)
	: TargetedIpcCommand(ProtocolConstants.Commands.SetProperty, TargetId, TimeoutMs);

public sealed record StartSendingCommandRequest(
	string StreamKind,
	int IntervalMs = 1_000,
	IReadOnlyList<string>? PropNames = null,
	string Format = "png",
	string? TargetId = null,
	int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.StartSending, TimeoutMs);

public sealed record StopSendingCommandRequest(string SubscriptionId, int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.StopSending, TimeoutMs);

public sealed record TypeTextCommandRequest(
	string Text,
	string? TargetId = null,
	bool ClearFirst = false,
	int? TimeoutMs = null)
	: IpcCommand(ProtocolConstants.Commands.TypeText, TimeoutMs);
