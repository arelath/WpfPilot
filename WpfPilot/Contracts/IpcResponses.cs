namespace WpfPilot.Contracts;

using System.Collections.Generic;

public sealed record StandardIpcResponse(bool? Success = null, string? Error = null, string? Value = null)
{
	public static StandardIpcResponse FromError(string error) =>
		new(Error: error);

	public static StandardIpcResponse PendingResult() =>
		WithValue(ProtocolConstants.Statuses.PendingResult);

	public static StandardIpcResponse StaleElement() =>
		WithValue(ProtocolConstants.Statuses.StaleElement);

	public static StandardIpcResponse Succeeded(bool success = true) =>
		new(Success: success);

	public static StandardIpcResponse UnserializableResult() =>
		WithValue(ProtocolConstants.Statuses.UnserializableResult);

	public static StandardIpcResponse WithValue(string value) =>
		new(Value: value);
}

public sealed record HelloCommandResponse(
	int ProtocolVersion,
	string? PayloadVersion,
	string PipeName,
	bool IsReusable);

public sealed record FindElementCommandResponse(IReadOnlyList<Dictionary<string, object?>> Nodes);

public sealed record PingCommandResponse(int RootCount, int NodeCount);

public sealed record PipeStatusCommandResponse(
	string PipeName,
	bool IsReusable,
	bool IsBusy,
	bool IsSending,
	IReadOnlyList<ActiveSubscriptionResponse> ActiveSubscriptions,
	int TotalCommandsHandled,
	string IdleMode);

public sealed record ActiveSubscriptionResponse(
	string SubscriptionId,
	string Kind,
	string? ConnectionId,
	int MessageCount);

public sealed record ScreenshotCommandResponse(string Base64Screenshot);

public sealed record StartSendingCommandResponse(string SubscriptionId, string StreamKind, string Status);

public sealed record StopSendingCommandResponse(string SubscriptionId, string Status);
