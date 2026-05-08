namespace WpfPilot.Cli.Utilities;

using System;
using System.Threading;

internal static class Cancellation
{
	public static ConsoleCancellationScope CreateConsoleCancellationScope()
	{
		return new ConsoleCancellationScope();
	}
}

internal sealed class ConsoleCancellationScope : IDisposable
{
	public ConsoleCancellationScope()
	{
		Handler = (_, args) =>
		{
			args.Cancel = true;
			TokenSource.Cancel();
		};
		Console.CancelKeyPress += Handler;
	}

	public void Dispose()
	{
		Console.CancelKeyPress -= Handler;
		TokenSource.Dispose();
	}

	public CancellationToken Token => TokenSource.Token;

	private CancellationTokenSource TokenSource { get; } = new CancellationTokenSource();
	private ConsoleCancelEventHandler Handler { get; }
}
