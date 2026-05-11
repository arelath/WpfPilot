namespace WpfPilot.Contracts;

public static class ProtocolConstants
{
	public static class Commands
	{
		public const string Click = "ClickCommand";
		public const string FindElement = "FindElementCommand";
		public const string Focus = "FocusCommand";
		public const string GetVisualTree = "GetVisualTreeCommand";
		public const string Hello = "HelloCommand";
		public const string Invoke = "InvokeCommand";
		public const string KeyPress = "KeyPressCommand";
		public const string KnownOperation = "KnownOperationCommand";
		public const string KnownRoutedEvent = "KnownRoutedEventCommand";
		public const string Ping = "PingCommand";
		public const string PipeStatus = "PipeStatusCommand";
		public const string RaiseEvent = "RaiseEventCommand";
		public const string Screenshot = "ScreenshotCommand";
		public const string SetProperty = "SetPropertyCommand";
		public const string StartSending = "StartSendingCommand";
		public const string StopSending = "StopSendingCommand";
		public const string TypeText = "TypeTextCommand";
	}

	public static class Properties
	{
		public const string AsSnapshot = "AsSnapshot";
		public const string Base64Screenshot = "Base64Screenshot";
		public const string ClearFirst = "ClearFirst";
		public const string Code = "Code";
		public const string DelayMs = "DelayMs";
		public const string Error = "Error";
		public const string EventName = "EventName";
		public const string Format = "Format";
		public const string Framework = "Framework";
		public const string GetRoutedEventArgs = "GetRoutedEventArgs";
		public const string IntervalMs = "IntervalMs";
		public const string Kind = "Kind";
		public const string Keys = "Keys";
		public const string MatcherCode = "MatcherCode";
		public const string MaxMatches = "MaxMatches";
		public const string MouseButton = "MouseButton";
		public const string Operation = "Operation";
		public const string PropNames = "PropNames";
		public const string PropertyName = "PropertyName";
		public const string PropertyValue = "PropertyValue";
		public const string Status = "Status";
		public const string StreamKind = "StreamKind";
		public const string SubscriptionId = "SubscriptionId";
		public const string Success = "Success";
		public const string TargetId = "TargetId";
		public const string Text = "Text";
		public const string TimeoutMs = "TimeoutMs";
		public const string Value = "Value";
	}

	public static class Statuses
	{
		public const string PendingResult = "PendingResult";
		public const string Started = "started";
		public const string StaleElement = "StaleElement";
		public const string Stopped = "stopped";
		public const string UnknownSubscription = "unknown-subscription";
		public const string UnserializableResult = "UnserializableResult";
	}

	public static class StreamKinds
	{
		public const string EventLog = "event-log";
		public const string Screenshot = "screenshot";
		public const string VisualTree = "visual-tree";
		public const string VisualTreeDelta = "visual-tree-delta";
	}
}
