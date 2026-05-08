namespace WpfPilot.Cli.Tests;

using NUnit.Framework;

[TestFixture]
public sealed class SmokeTests
{
	[Test]
	public void ProgramMainReturnsSuccess()
	{
		Assert.AreEqual(0, Program.Main(System.Array.Empty<string>()));
	}
}
