namespace WpfPilot;

/// <summary>
/// Controls expression payload serialization behavior.
/// </summary>
public static class ExpressionPayloadOptions
{
	/// <summary>
	/// Allows expressions that synchronously block on <see cref="System.Threading.Tasks.Task"/> instances to be serialized.
	/// This is disabled by default because blocking on UI-thread tasks can deadlock the target WPF process.
	/// </summary>
	public static bool AllowUnsafeSyncOverAsync { get; set; }
}
