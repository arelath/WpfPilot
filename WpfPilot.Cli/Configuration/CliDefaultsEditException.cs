namespace WpfPilot.Cli.Configuration;

using System;

public sealed class CliDefaultsEditException : Exception
{
	public CliDefaultsEditException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public CliDefaultsEditException(string code, string message, Exception innerException)
		: base(message, innerException)
	{
		Code = code;
	}

	public string Code { get; }
}
