namespace WpfPilot.Cli.Targeting;

using System;

public sealed class TargetResolutionException : Exception
{
	public TargetResolutionException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public string Code { get; }
}
