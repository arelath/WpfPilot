namespace WpfPilot.Cli.Tests;

using NUnit.Framework;
using WpfPilot.Cli.Output;

[TestFixture]
public sealed class ExitCodeMapperTests
{
	[TestCase(null, 0)]
	[TestCase("invalid-arguments", 1)]
	[TestCase("target-not-found", 2)]
	[TestCase("ambiguous-target", 2)]
	[TestCase("unsupported-target", 3)]
	[TestCase("attach-failed", 4)]
	[TestCase("injection-failed", 4)]
	[TestCase("pipe-failed", 5)]
	[TestCase("protocol-error", 5)]
	[TestCase("command-timeout", 6)]
	[TestCase("target-exited", 7)]
	[TestCase("no-match", 8)]
	[TestCase("unexpected-error", 9)]
	[TestCase("pipe-busy", 10)]
	public void MapsDocumentedErrorCodes(string? code, int expectedExitCode)
	{
		var error = code is null ? null : new CliError(code, "message");

		Assert.AreEqual(expectedExitCode, ExitCodeMapper.Map(error));
	}
}
