namespace WpfPilot.Cli.Services;

using System;

public sealed class ActionGate
{
	public const string StrictActionsEnvironmentVariable = "WPFPILOT_CLI_STRICT_ACTIONS";

	public ActionGate(Func<string, string?>? getEnvironmentVariable = null)
	{
		GetEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
	}

	public void EnsureAllowed(ActionGateOptions options)
	{
		_ = options ?? throw new ArgumentNullException(nameof(options));

		if (IsStrictModeEnabled() && !options.AllowActions)
			throw new ActionGateException("action-denied", "Action commands are disabled in strict mode. Pass --allow-actions to run this command.");

		if (options.IsArbitraryInvoke && !options.AllowArbitraryInvoke)
			throw new ActionGateException("arbitrary-invoke-denied", "Arbitrary invoke is disabled. Pass --allow-arbitrary-invoke to run this command.");
	}

	private bool IsStrictModeEnabled()
	{
		var value = GetEnvironmentVariable(StrictActionsEnvironmentVariable);
		return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
			string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
			string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
	}

	private Func<string, string?> GetEnvironmentVariable { get; }
}

public sealed record ActionGateOptions(bool AllowActions, bool AllowArbitraryInvoke, bool IsArbitraryInvoke);

public sealed class ActionGateException : Exception
{
	public ActionGateException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public string Code { get; }
}
