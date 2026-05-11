namespace WpfPilot.Utility;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

internal static class ThreadUtility
{
	public static UIThreadRunResult RunOnUIThread(Action<object> action)
	{
		_ = action ?? throw new ArgumentNullException(nameof(action));

		foreach (var target in FindApplicationRoots())
		{
			if (target.Dispatcher.CheckAccess())
				action(target.Roots);
			else
				target.Dispatcher.Invoke(() => action(target.Roots));

			return UIThreadRunResult.Finished;
		}

		return UIThreadRunResult.Unable;
	}

	public static async Task<UIThreadRunResult> RunOnUIThreadAsync(Func<object, Task> action)
	{
		_ = action ?? throw new ArgumentNullException(nameof(action));

		foreach (var target in FindApplicationRoots())
		{
			if (target.Dispatcher.CheckAccess())
			{
				await action(target.Roots);
				return UIThreadRunResult.Finished;
			}

			var actionTask = await target.Dispatcher
				.InvokeAsync(() => action(target.Roots))
				.Task
				.ConfigureAwait(false);

			await actionTask.ConfigureAwait(false);
			return UIThreadRunResult.Finished;
		}

		return UIThreadRunResult.Unable;
	}

	public static Task<UIThreadRunResult> RunOnStaThread(Func<Task<UIThreadRunResult>> func)
	{
		var tcs = new TaskCompletionSource<UIThreadRunResult>();

		Thread thread = new Thread(() =>
		{
			_ = RunAsync();

			async Task RunAsync()
			{
				try
				{
					var result = await func().ConfigureAwait(false);
					tcs.SetResult(result);
				}
				catch (Exception ex)
				{
					tcs.SetException(ex);
				}
			}
		});

		thread.SetApartmentState(ApartmentState.STA);
		thread.IsBackground = true;
		thread.Start();

		return tcs.Task;
	}

	private static IReadOnlyList<PresentationSource> GetPresentationSources()
	{
		var presentationSources = new List<PresentationSource>();
		foreach (PresentationSource? presentationSource in PresentationSource.CurrentSources)
		{
			if (presentationSource == null)
				continue;
			presentationSources.Add(presentationSource);
		}

		return presentationSources;
	}

	private static IEnumerable<UIThreadTarget> FindApplicationRoots()
	{
		var presentationSources = GetPresentationSources();
		foreach (var presentationSource in presentationSources)
		{
			var rootVisual = presentationSource.RunInDispatcher(() => presentationSource.RootVisual);

			object? rootObject = rootVisual;
			if (Application.Current is not null && Application.Current.Dispatcher == presentationSource.Dispatcher)
				rootObject = Application.Current;

			if (rootObject is null)
				continue;

			var dispatcher = (rootObject as DispatcherObject)?.Dispatcher ?? presentationSource.Dispatcher;
			if (dispatcher is null || rootObject is not Application app)
				continue;

			var roots = presentationSources
				.Where(p => p != presentationSource)
				.Select(x => x.RunInDispatcher(() => x.RootVisual))
				.OfType<Visual>()
				.ToList();

			yield return new UIThreadTarget(dispatcher, new AppRoots(app, roots));
		}
	}

	private static T RunInDispatcher<T>(this DispatcherObject? dispatcherObject, Func<T> action, DispatcherPriority priority = DispatcherPriority.Normal)
	{
		if (dispatcherObject is null)
			return action();

		var dispatcher = dispatcherObject.Dispatcher;
		if (dispatcher.CheckAccess())
			return action();

		return (T) dispatcher.Invoke(priority, action);
	}

	internal enum UIThreadRunResult
	{
		Unable,
		Finished,
		Pending, // Could occur when `ShowDialog` is invoked.
	}

	private sealed class UIThreadTarget
	{
		public UIThreadTarget(Dispatcher dispatcher, AppRoots roots)
		{
			Dispatcher = dispatcher;
			Roots = roots;
		}

		public Dispatcher Dispatcher { get; }
		public AppRoots Roots { get; }
	}
}
