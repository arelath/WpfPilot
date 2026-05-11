namespace WpfPilot.Utility.WpfUtility.Tree;

using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using WpfPilot.Utility.WpfUtility.SelectionHighlight;

internal class AutomationPeerTreeItem : TreeItem
{
	public AutomationPeerTreeItem(AutomationPeer target, TreeItem? parent, TreeService treeService)
		: base(target, parent, treeService)
	{
		if (this.Target is UIElementAutomationPeer { Owner: { } } uiElementAutomationPeer)
		{
			this.Visual = uiElementAutomationPeer.Owner;
		}
	}

	public Visual? Visual { get; }

	protected override void ReloadCore()
	{
		if (this.Visual is not null)
		{
			// We just want to include the owner as a tree item, but not its children.
			this.AddChild(this.TreeService.Construct(this.Visual, this, omitChildren: true));
		}

		foreach (var child in TreeService.GetChildren(this))
		{
			if (child is null)
			{
				continue;
			}

			this.AddChild(this.TreeService.Construct(child, this));
		}
	}

	protected override void OnIsSelectedChanged()
	{
		if (this.IsSelected && this.Visual is DependencyObject dependencyObject)
			UIHighlight.Select(dependencyObject);
	}
}
