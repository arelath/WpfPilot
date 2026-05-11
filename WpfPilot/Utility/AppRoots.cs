namespace WpfPilot.Utility;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WpfPilot.Utility.WpfUtility.Tree;
using WinForms = System.Windows.Forms;

internal class AppRoots
{
	public AppRoots(Application app, IReadOnlyList<Visual> visuals)
		: this(app, visuals, Array.Empty<WinForms.Form>())
	{
	}

	public AppRoots(Application app, IReadOnlyList<Visual> visuals, IReadOnlyList<WinForms.Form> winForms)
		: this(app, visuals, winForms, Array.Empty<NativeWindow>())
	{
	}

	public AppRoots(
		Application app,
		IReadOnlyList<Visual> visuals,
		IReadOnlyList<WinForms.Form> winForms,
		IReadOnlyList<NativeWindow> nativeWindows)
	{
		App = app;
		Visuals = visuals;
		WinForms = winForms;
		NativeWindows = nativeWindows;
	}

	// The root Application.
	public Application App { get; }

	// Other visual roots that are not the application.
	// For example, context menus or other special roots that are not within the `Application` visual tree.
	public IReadOnlyList<Visual> Visuals { get; }

	// Top-level WinForms forms that are not already represented by a WPF host bridge.
	public IReadOnlyList<WinForms.Form> WinForms { get; }

	// Top-level native dialog HWNDs that are outside the managed WPF/WinForms trees.
	public IReadOnlyList<NativeWindow> NativeWindows { get; }
}

internal sealed class WinFormsAppRoots
{
	public WinFormsAppRoots(IEnumerable<WinForms.Form> forms)
		: this(forms, Array.Empty<NativeWindow>())
	{
	}

	public WinFormsAppRoots(IEnumerable<WinForms.Form> forms, IEnumerable<NativeWindow> nativeWindows)
	{
		Forms = forms.Where(form => form is not null).ToArray();
		NativeWindows = nativeWindows.Where(window => window is not null).ToArray();
	}

	public IReadOnlyList<WinForms.Form> Forms { get; }

	public IReadOnlyList<NativeWindow> NativeWindows { get; }
}

internal sealed class NativeWindowAppRoots
{
	public NativeWindowAppRoots(IEnumerable<NativeWindow> windows)
	{
		Windows = windows.Where(window => window is not null).ToArray();
	}

	public IReadOnlyList<NativeWindow> Windows { get; }
}
