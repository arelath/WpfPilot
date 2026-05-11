#pragma warning disable SA1401

namespace WpfPilot.Utility.WpfUtility.Tree;

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Helpers;
using WinForms = System.Windows.Forms;

internal sealed class TreeService : IDisposable, INotifyPropertyChanged
{
	public List<Dictionary<string, object?>> AllNodes;
	private TreeItem? rootTreeItem;
	private HashSet<string> propNames;
	private HashSet<Guid> visitedTargets;

	public TreeService(HashSet<string> propNames)
	{
		this.propNames = propNames;
		this.visitedTargets = new HashSet<Guid>();
		this.AllNodes = new List<Dictionary<string, object?>>(propNames.Count > 0 ? 1_000 : 0);
	}

	public TreeItem? RootTreeItem
	{
		get => this.rootTreeItem;
		set
		{
			if (Equals(value, this.rootTreeItem))
			{
				return;
			}

			this.rootTreeItem = value;

			this.OnPropertyChanged();
		}
	}

	public bool ContainsWpfTargets { get; private set; }

	public bool ContainsWinFormsTargets { get; private set; }

	public IEnumerable GetChildren(TreeItem treeItem)
	{
		if (treeItem.OmitChildren)
		{
			return Enumerable.Empty<object>();
		}

		return this.GetChildren(treeItem.Target);
	}

	public IEnumerable GetChildren(object target)
	{
		if (target is null)
		{
			yield break;
		}

		if (target is NativeWindow nativeWindow)
		{
			foreach (var childWindow in NativeWindowService.GetChildren(nativeWindow))
				yield return childWindow;

			yield break;
		}

		if (target is NativeAutomationElement nativeAutomationElement)
		{
			foreach (var child in NativeWindowService.GetAutomationChildren(nativeAutomationElement))
				yield return child;

			yield break;
		}

		var bridgeChild = GetHybridBridgeChild(target);
		if (bridgeChild is not null)
		{
			yield return bridgeChild;
			yield break;
		}

		if (target is DependencyObject dependencyObject && (target is Visual || target is Visual3D))
		{
			var childrenCount = VisualTreeHelper.GetChildrenCount(dependencyObject);

			for (var i = 0; i < childrenCount; i++)
			{
				var child = VisualTreeHelper.GetChild(dependencyObject, i);
				yield return child;
			}

			yield break;
		}

		if (target is WinForms.Control winFormsControl)
		{
			foreach (WinForms.Control? childControl in winFormsControl.Controls)
			{
				if (childControl is not null)
					yield return childControl;
			}
		}
	}

	public TreeItem Construct(object target, TreeItem? parent, bool omitChildren = false)
	{
		this.TrackFramework(target);

		var treeItem = target switch
		{
			AutomationPeer typedTarget => new AutomationPeerTreeItem(typedTarget, parent, this),
			ResourceDictionaryWrapper typedTarget => new ResourceDictionaryTreeItem(typedTarget, parent, this),
			ResourceDictionary typedTarget => new ResourceDictionaryTreeItem(typedTarget, parent, this),
			System.Windows.Application typedTarget => new ApplicationTreeItem(typedTarget, parent, this),
			AppRoots typedTarget => new AppRootsTreeItem(typedTarget, parent, this),
			WinFormsAppRoots typedTarget => new WinFormsAppRootsTreeItem(typedTarget, parent, this),
			NativeWindowAppRoots typedTarget => new NativeWindowAppRootsTreeItem(typedTarget, parent, this),
			NativeWindow typedTarget => new NativeWindowTreeItem(typedTarget, parent, this),
			NativeAutomationElement typedTarget => new NativeAutomationElementTreeItem(typedTarget, parent, this),
			WinForms.Control typedTarget => new WinFormsControlTreeItem(typedTarget, parent, this),
			Window typedTarget => new WindowTreeItem(typedTarget, parent, this),
			Popup typedTarget => new PopupTreeItem(typedTarget, parent, this),
			System.Windows.Controls.Image typedTarget => new ImageTreeItem(typedTarget, parent, this),
			DependencyObject typedTarget => this.ConstructFromDependencyObject(parent, typedTarget),
			_ => new TreeItem(target, parent, this)
		};

		treeItem.OmitChildren = omitChildren;
		treeItem.Reload();

		if (this.propNames.Count != 0 && !visitedTargets.Contains(treeItem.Target.GetRefId()))
		{
			visitedTargets.Add(treeItem.Target.GetRefId());

			var propertyDict = new Dictionary<string, object>();
			var properties = PropInfo.GetSnapshotProperties(treeItem.Target, propNames);

			// Maintainers note: When changing any of these values, consider adding a converter for the string representation in `RemoteCommands.SetPropertyCommand`.
			// The above allows devs to more intuitively set these values in the test suite. Eg `element["FontWeight"] = "Light";`
			foreach (var property in properties)
			{
				var value = property.Value switch
				{
					// Newtonsoft can serialize these types fine.
					// The issue is the client (test suite) may not have access to the types, so we serialize them as strings.
					Type theType => theType.FullName,
					Enum theEnum => theEnum.ToString(),
					Brush theBrush => theBrush.ToString(),
					FontFamily theFontFamily => theFontFamily.ToString(),

					// These types can be serialized by Newtsonsoft and the client, but people would rather have a string representation.
					Size theSize => theSize.ToString(),
					Point thePoint => thePoint.ToString(),
					Thickness theThickness => theThickness.ToString(),
					Rect theRect => theRect.ToString(),
					FontWeight theFontWeight => theFontWeight.ToString(),
					FontStyle theFontStyle => theFontStyle.ToString(),
					FontStretch theFontStretch => theFontStretch.ToString(),

					// Just pass the value through.
					Guid => property.Value,
					DateTime => property.Value,
					string => property.Value,
					_ when property.Value != null && property.Value.GetType().IsPrimitive => property.Value,

					// Otherwise default to `ToString()`. The underlying type cannot be safely used, because the client may not have access to the type.
					_ => property.Value?.ToString(),
				};
				if (value is not null)
					propertyDict[property.Name] = WrappedArg<object>.Wrap(value)!;
			}

			var node = new Dictionary<string, object?>
			{
				[ProtocolConstants.Properties.TargetId] = treeItem.Target.GetTargetId(),
				["TypeName"] = treeItem.NodeTypeName,
				[ProtocolConstants.Properties.Framework] = GetFrameworkName(treeItem.Target),
				["Properties"] = propertyDict,
				["ParentId"] = parent?.Target?.GetTargetId(),
				["ChildIds"] = treeItem.Children.Select(x => x.Target.GetTargetIdString()).ToArray(),
			};
			AllNodes.Add(node);
		}

		if (parent is null)
		{
			// If the parent is null this should be our new root element
			this.RootTreeItem = treeItem;

			foreach (var child in treeItem.Children)
			{
				if (child is ResourceDictionaryTreeItem)
				{
					continue;
				}

				child.ExpandTo();
			}

			return this.RootTreeItem;
		}

		return treeItem;
	}

	private DependencyObjectTreeItem ConstructFromDependencyObject(TreeItem? parent, DependencyObject dependencyObject)
	{
		if (WebBrowserTreeItem.IsWebBrowserWithDevToolsSupport(dependencyObject))
		{
			return new WebBrowserTreeItem(dependencyObject, parent, this);
		}

		return new DependencyObjectTreeItem(dependencyObject, parent, this);
	}

	private void TrackFramework(object target)
	{
		if (target is AppRoots || target is DependencyObject || target is System.Windows.Application)
			this.ContainsWpfTargets = true;

		if (target is WinFormsAppRoots || target is WinForms.Control)
			this.ContainsWinFormsTargets = true;
	}

	private static object? GetHybridBridgeChild(object target)
	{
		var typeName = target.GetType().FullName;
		if (!string.Equals(typeName, "System.Windows.Forms.Integration.ElementHost", StringComparison.Ordinal) &&
			!string.Equals(typeName, "System.Windows.Forms.Integration.WindowsFormsHost", StringComparison.Ordinal))
		{
			return null;
		}

		return target.GetType()
			.GetProperty("Child", BindingFlags.Instance | BindingFlags.Public)
			?.GetValue(target);
	}

	private static string GetFrameworkName(object target)
	{
		return target switch
		{
			NativeAutomationElement => "UIA",
			NativeWindow => "Win32",
			NativeWindowAppRoots => "Win32",
			WinForms.Control => "WinForms",
			WinFormsAppRoots roots when roots.NativeWindows.Count > 0 => "Hybrid",
			WinFormsAppRoots => "WinForms",
			AppRoots appRoots when appRoots.WinForms.Count > 0 => "Hybrid",
			AppRoots => "WPF",
			System.Windows.Application => "WPF",
			DependencyObject => "WPF",
			_ => "Unknown",
		};
	}

	public void Dispose()
	{
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	public void OnPropertyChanged([CallerMemberName] string? propertyName = null)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}
