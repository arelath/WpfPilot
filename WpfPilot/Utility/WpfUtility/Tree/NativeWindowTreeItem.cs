namespace WpfPilot.Utility.WpfUtility.Tree;

internal sealed class NativeWindowTreeItem : TreeItem
{
	private readonly NativeWindow window;

	public NativeWindowTreeItem(NativeWindow window, TreeItem? parent, TreeService treeService)
		: base(window, parent, treeService)
	{
		this.window = window;
	}

	public override string NodeTypeName => this.window.MappedTypeName;

	protected override string GetName()
	{
		return this.window.Name;
	}

	protected override void ReloadCore()
	{
		foreach (var child in this.TreeService.GetChildren(this))
		{
			if (child is not null)
				this.AddChild(this.TreeService.Construct(child, this));
		}
	}
}
