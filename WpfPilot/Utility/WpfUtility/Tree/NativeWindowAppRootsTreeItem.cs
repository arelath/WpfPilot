namespace WpfPilot.Utility.WpfUtility.Tree;

internal sealed class NativeWindowAppRootsTreeItem : TreeItem
{
	private readonly NativeWindowAppRoots roots;

	public NativeWindowAppRootsTreeItem(NativeWindowAppRoots roots, TreeItem? parent, TreeService treeService)
		: base(roots, parent, treeService)
	{
		this.roots = roots;
		this.IsExpanded = true;
	}

	public override string DisplayName => "Native Win32 Windows";

	public override string NodeTypeName => "NativeWindowRoots";

	protected override string GetName()
	{
		return "Native Win32 Windows";
	}

	protected override void ReloadCore()
	{
		foreach (var window in this.roots.Windows)
		{
			if (window.Exists)
				this.AddChild(this.TreeService.Construct(window, this));
		}
	}
}
