namespace WpfPilot.AppDriverPayload;

using System;
using System.Threading;
using WpfPilot.Interop;
using WpfPilot.Utility;

internal sealed class ReusablePipeSession
{
	public ReusablePipeSession(string pipeName)
		: this(pipeName, RunReusableCommandLoop)
	{
	}

	public ReusablePipeSession(string pipeName, Action<string> runCommandLoop)
		: this(pipeName, session => runCommandLoop(session.PipeName))
	{
	}

	private ReusablePipeSession(string pipeName, Action<ReusablePipeSession> runCommandLoop)
	{
		PipeName = pipeName ?? throw new ArgumentNullException(nameof(pipeName));
		RunCommandLoop = runCommandLoop ?? throw new ArgumentNullException(nameof(runCommandLoop));
	}

	public void Start()
	{
		if (Interlocked.Exchange(ref Started, 1) == 1)
			return;

		var thread = new Thread(() => RunCommandLoop(this))
		{
			IsBackground = true,
			Name = $"{nameof(ReusablePipeSession)}:{PipeName}",
		};
		thread.Start();
	}

	public string PipeName { get; }
	public bool IsStarted => Started == 1;
	public bool IsBusy { get; private set; }
	public int TotalCommandsHandled { get; private set; }

	private Action<ReusablePipeSession> RunCommandLoop { get; }
	private int Started;

	private static void RunReusableCommandLoop(ReusablePipeSession session)
	{
		Log.Info($"Processing reusable CLI commands using pipe `{session.PipeName}`");

		using var channel = new ReusableNamedPipeServer(session.PipeName);
		while (true)
		{
			NamedPipeServer.Command? command = null;
			try
			{
				command = channel.WaitForNextCommand();
				if (!command.HasValue)
					continue;

				session.IsBusy = true;
				session.TotalCommandsHandled++;
				try
				{
					var result = AppDriverPayload.ProcessCommandWithUi(command.Value, session);
					if (result == ThreadUtility.UIThreadRunResult.Unable)
						return;
				}
				finally
				{
					session.IsBusy = false;
				}
			}
			catch (Exception ex)
			{
				if (command.HasValue && !command.Value.CheckHasResponded())
					command.Value.Respond(new { Error = ex.ToString() });

				Log.Info($"Reusable pipe listener recovered from client failure.\n{ex}");
			}
		}
	}
}
