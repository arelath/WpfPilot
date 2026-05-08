namespace WpfPilot.Cli.Connection;

using System;
using System.Linq;

public static class CliPipeName
{
	public static string ForProcess(int processId, string? pipeId = null)
	{
		if (processId <= 0)
			throw new ArgumentOutOfRangeException(nameof(processId), "Process ID must be positive.");

		if (string.IsNullOrWhiteSpace(pipeId))
			return $"wpfpilot-cli-v1-pid-{processId}";

		ValidatePipeId(pipeId);
		return $"wpfpilot-cli-v1-pid-{processId}-{pipeId}";
	}

	private static void ValidatePipeId(string pipeId)
	{
		if (pipeId.Length > 64)
			throw new ArgumentException("Pipe ID must be 64 characters or fewer.", nameof(pipeId));

		var valid = pipeId.All(x =>
			char.IsLetterOrDigit(x) ||
			x == '-' ||
			x == '_' ||
			x == '.');

		if (!valid)
			throw new ArgumentException("Pipe ID can only contain letters, digits, hyphens, underscores, and periods.", nameof(pipeId));
	}
}
