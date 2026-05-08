namespace WpfPilot.Cli.Connection;

using System;

public sealed class CliAppSessionException : Exception
{
	public CliAppSessionException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public string Code { get; }
}
