namespace WpfPilot.Cli.Tests;

using System;
using System.Threading;
using NUnit.Framework;

[SetUpFixture]
public sealed class SharedTestRunLock : IDisposable
{
	[OneTimeSetUp]
	public void Acquire()
	{
		testRunMutex = new Mutex(false, MutexName);
		try
		{
			if (!testRunMutex.WaitOne(TimeSpan.FromMinutes(10)))
				Assert.Fail($"Timed out waiting for the shared WpfPilot test lock: {MutexName}");
		}
		catch (AbandonedMutexException)
		{
			// The previous owner exited without releasing; this thread now owns the mutex.
		}
	}

	[OneTimeTearDown]
	public void Release()
	{
		if (testRunMutex is null)
			return;

		try
		{
			testRunMutex.ReleaseMutex();
		}
		finally
		{
			testRunMutex.Dispose();
			testRunMutex = null;
		}
	}

	public void Dispose()
	{
		testRunMutex?.Dispose();
	}

	private const string MutexName = "WpfPilot.SharedTestRun";
	private Mutex? testRunMutex;
}
