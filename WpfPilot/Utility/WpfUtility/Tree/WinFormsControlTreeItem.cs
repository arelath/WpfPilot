namespace WpfPilot.Utility.WpfUtility.Tree;

using WinForms = System.Windows.Forms;

internal sealed class WinFormsControlTreeItem : TreeItem
{
	private readonly WinForms.Control control;

	public WinFormsControlTreeItem(WinForms.Control control, TreeItem? parent, TreeService treeService)
		: base(control, parent, treeService)
	{
		this.control = control;
	}

	protected override string GetName()
	{
		if (!string.IsNullOrWhiteSpace(this.control.Name))
			return this.control.Name;

		return this.control.Text ?? string.Empty;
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
