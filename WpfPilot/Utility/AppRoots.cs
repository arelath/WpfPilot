namespace WpfPilot.Utility;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WinForms = System.Windows.Forms;

internal class AppRoots
{
	public AppRoots(Application app, IReadOnlyList<Visual> visuals)
		: this(app, visuals, Array.Empty<WinForms.Form>())
	{
	}

	public AppRoots(Application app, IReadOnlyList<Visual> visuals, IReadOnlyList<WinForms.Form> winForms)
	{
		App = app;
		Visuals = visuals;
		WinForms = winForms;
	}

	// The root Application.
	public Application App { get; }

	// Other visual roots that are not the application.
	// For example, context menus or other special roots that are not within the `Application` visual tree.
	public IReadOnlyList<Visual> Visuals { get; }

	// Top-level WinForms forms that are not already represented by a WPF host bridge.
	public IReadOnlyList<WinForms.Form> WinForms { get; }
}

internal sealed class WinFormsAppRoots
{
	public WinFormsAppRoots(IEnumerable<WinForms.Form> forms)
	{
		Forms = forms.Where(form => form is not null).ToArray();
	}

	public IReadOnlyList<WinForms.Form> Forms { get; }
}
