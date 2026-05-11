// (c) Copyright Cory Plotts.
// This source is subject to the Microsoft Public License (Ms-PL).
// Please see http://go.microsoft.com/fwlink/?LinkID=131993 for details.
// All other rights reserved.

namespace WpfPilot.Utility.WpfUtility.Tree;

using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Helpers;
using WpfPilot.Utility.WpfUtility.SelectionHighlight;

/// <summary>
/// Main class that represents a visual in the visual tree
/// </summary>
internal class DependencyObjectTreeItem : ResourceContainerTreeItem
{
	public DependencyObjectTreeItem(DependencyObject target, TreeItem? parent, TreeService treeService)
		: base(target, parent, treeService)
	{
		this.DependencyObject = target;
		this.Visual = target as Visual;
	}

	public DependencyObject DependencyObject { get; }

	public Visual? Visual { get; }

	public override Visual? MainVisual => this.Visual;

	public override Brush TreeBackgroundBrush => Brushes.Transparent;

	public override Brush? VisualBrush
	{
		get
		{
			var brush = VisualCaptureUtil.CreateVisualBrushSafe(this.Visual);
			if (brush is not null)
			{
				brush.Stretch = Stretch.Uniform;
			}

			return brush;
		}
	}

	protected override IEnumerable<ResourceDictionaryWrapper?> ResourceDictionary
	{
		get
		{
			switch (this.Target)
			{
				case FrameworkElement fe:
					yield return fe.Resources;

					{
						var resources = FrameworkElementHelper.GetStyle(fe)?.Resources;
						if (resources is not null)
						{
							yield return new ResourceDictionaryWrapper(resources, "style");
						}
					}

					{
						var resources = FrameworkElementHelper.GetTemplate(fe)?.Resources;
						if (resources is not null)
						{
							yield return new ResourceDictionaryWrapper(resources, "template");
						}
					}

					{
						var resources = FrameworkElementHelper.GetThemeStyle(fe)?.Resources;
						if (resources is not null)
						{
							yield return new ResourceDictionaryWrapper(resources, "theme style");
						}
					}

					break;

				case FrameworkContentElement fce:
					yield return fce.Resources;

					{
						var resources = FrameworkElementHelper.GetStyle(fce)?.Resources;
						if (resources is not null)
						{
							yield return new ResourceDictionaryWrapper(resources, "style");
						}
					}

					{
						var resources = FrameworkElementHelper.GetThemeStyle(fce)?.Resources;
						if (resources is not null)
						{
							yield return new ResourceDictionaryWrapper(resources, "theme style");
						}
					}

					break;
			}
		}
	}

	protected override void OnIsSelectedChanged()
	{
		if (this.IsSelected && this.Target is DependencyObject dependencyObject)
			UIHighlight.Select(dependencyObject);
	}

	protected override void ReloadCore()
	{
		// having the call to base.ReloadCore here ... puts the application resources at the very top of the tree view.
		// this used to be at the bottom. putting it here makes it consistent (and easier to use) with ApplicationTreeItem
		base.ReloadCore();

		foreach (var child in TreeService.GetChildren(this))
		{
			if (child is null)
			{
				continue;
			}

			this.AddChild(this.TreeService.Construct(child, this));
		}
	}
}
