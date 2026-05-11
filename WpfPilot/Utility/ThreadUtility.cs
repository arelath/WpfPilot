namespace WpfPilot.Utility;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WpfPilot.Utility.WpfUtility.Tree;
using WinForms = System.Windows.Forms;

internal static class ThreadUtility
{
	public static UIThreadRunResult RunOnUIThread(Action<object> action)
	{
		_ = action ?? throw new ArgumentNullException(nameof(action));

		foreach (var target in FindApplicationRoots())
		{
			target.Invoke(() => action(target.Roots));
			return UIThreadRunResult.Finished;
		}

		return UIThreadRunResult.Unable;
	}

	public static async Task<UIThreadRunResult> RunOnUIThreadAsync(Func<object, Task> action)
	{
		_ = action ?? throw new ArgumentNullException(nameof(action));

		foreach (var target in FindApplicationRoots())
		{
			await target.InvokeAsync(() => action(target.Roots)).ConfigureAwait(false);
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
		var winForms = GetOpenForms();
		var nativeWindows = NativeWindowService.GetRootWindowsForCurrentProcess();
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

			yield return UIThreadTarget.FromDispatcher(dispatcher, new AppRoots(app, roots, winForms, nativeWindows));
		}

		if (winForms.Count == 0)
			yield break;

		var winFormsRoot = winForms.Count == 1 && nativeWindows.Count == 0
			? (object) winForms[0]
			: new WinFormsAppRoots(winForms, nativeWindows);
		foreach (var form in winForms)
		{
			if (form.IsDisposed || !form.IsHandleCreated)
				continue;

			yield return UIThreadTarget.FromWinFormsControl(form, winFormsRoot);
		}
	}

	private static IReadOnlyList<WinForms.Form> GetOpenForms()
	{
		try
		{
			return WinForms.Application.OpenForms
				.Cast<WinForms.Form?>()
				.Where(form => form is not null && !form.IsDisposed)
				.Cast<WinForms.Form>()
				.ToArray();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
		{
			return Array.Empty<WinForms.Form>();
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
		private readonly Action<Action> invoke;
		private readonly Func<Func<Task>, Task> invokeAsync;

		private UIThreadTarget(
			object roots,
			Action<Action> invoke,
			Func<Func<Task>, Task> invokeAsync)
		{
			Roots = roots;
			this.invoke = invoke;
			this.invokeAsync = invokeAsync;
		}

		public object Roots { get; }

		public static UIThreadTarget FromDispatcher(Dispatcher dispatcher, object roots)
		{
			return new UIThreadTarget(
				roots,
				action =>
				{
					if (dispatcher.CheckAccess())
						action();
					else
						dispatcher.Invoke(action);
				},
				async action =>
				{
					if (dispatcher.CheckAccess())
					{
						await action().ConfigureAwait(false);
						return;
					}

					var actionTask = await dispatcher
						.InvokeAsync(action)
						.Task
						.ConfigureAwait(false);

					await actionTask.ConfigureAwait(false);
				});
		}

		public static UIThreadTarget FromWinFormsControl(WinForms.Control control, object roots)
		{
			return new UIThreadTarget(
				roots,
				action =>
				{
					if (control.IsDisposed)
						return;

					if (control.InvokeRequired)
						control.Invoke(action);
					else
						action();
				},
				async action =>
				{
					if (control.IsDisposed)
						return;

					if (!control.InvokeRequired)
					{
						await action().ConfigureAwait(false);
						return;
					}

					var taskSource = new TaskCompletionSource<Task>();
					control.BeginInvoke(new Action(() =>
					{
						try
						{
							taskSource.SetResult(action());
						}
						catch (Exception ex)
						{
							taskSource.SetException(ex);
						}
					}));

					var actionTask = await taskSource.Task.ConfigureAwait(false);
					await actionTask.ConfigureAwait(false);
				});
		}

		public void Invoke(Action action)
		{
			this.invoke(action);
		}

		public Task InvokeAsync(Func<Task> action)
		{
			return this.invokeAsync(action);
		}
	}
}
