namespace WpfPilot.AppDriverPayload;

using System;
using System.Collections.Concurrent;

internal static class ReusablePipeSessionRegistry
{
	public static ReusablePipeSession GetOrStart(string pipeName, Action<string> runCommandLoop)
	{
		var session = Sessions.GetOrAdd(pipeName, x => new ReusablePipeSession(x, runCommandLoop));
		session.Start();
		return session;
	}

	public static ReusablePipeSession GetOrStart(string pipeName)
	{
		var session = Sessions.GetOrAdd(pipeName, x => new ReusablePipeSession(x));
		session.Start();
		return session;
	}

	public static bool TryGet(string pipeName, out ReusablePipeSession? session)
	{
		return Sessions.TryGetValue(pipeName, out session);
	}

	internal static void ClearForTests()
	{
		Sessions.Clear();
	}

	internal static int Count => Sessions.Count;

	private static ConcurrentDictionary<string, ReusablePipeSession> Sessions { get; } = new();
}
