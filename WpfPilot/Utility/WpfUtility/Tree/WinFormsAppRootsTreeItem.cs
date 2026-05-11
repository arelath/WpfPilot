namespace WpfPilot.Utility.WpfUtility.Tree;

internal sealed class WinFormsAppRootsTreeItem : TreeItem
{
	private readonly WinFormsAppRoots roots;

	public WinFormsAppRootsTreeItem(WinFormsAppRoots roots, TreeItem? parent, TreeService treeService)
		: base(roots, parent, treeService)
	{
		this.roots = roots;
		this.IsExpanded = true;
	}

	public override string DisplayName => "Windows Forms";

	protected override string GetName()
	{
		return "Windows Forms";
	}

	protected override void ReloadCore()
	{
		foreach (var form in this.roots.Forms)
		{
			if (!form.IsDisposed)
				this.AddChild(this.TreeService.Construct(form, this));
		}

		foreach (var nativeWindow in this.roots.NativeWindows)
		{
			if (nativeWindow.Exists)
				this.AddChild(this.TreeService.Construct(nativeWindow, this));
		}
	}
}
