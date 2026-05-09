namespace WpfPilot.Cli.Configuration;

using System;

public sealed class CliDefaultsException : Exception
{
	public CliDefaultsException(string message)
		: base(message)
	{
	}

	public CliDefaultsException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
