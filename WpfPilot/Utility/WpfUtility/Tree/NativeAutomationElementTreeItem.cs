namespace WpfPilot.Utility.WpfUtility.Tree;

internal sealed class NativeAutomationElementTreeItem : TreeItem
{
	private readonly NativeAutomationElement automationElement;

	public NativeAutomationElementTreeItem(NativeAutomationElement automationElement, TreeItem? parent, TreeService treeService)
		: base(automationElement, parent, treeService)
	{
		this.automationElement = automationElement;
	}

	public override string NodeTypeName => this.automationElement.MappedTypeName;

	protected override string GetName()
	{
		return this.automationElement.Name;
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
