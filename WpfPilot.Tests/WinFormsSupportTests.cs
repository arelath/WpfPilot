namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms.Integration;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Helpers;
using WpfPilot.Utility.WpfUtility.Tree;
using Command = WpfPilot.Interop.NamedPipeServer.Command;
using WinForms = System.Windows.Forms;
using WpfButton = System.Windows.Controls.Button;

[TestFixture]
public sealed class WinFormsSupportTests
{
	[Test]
	public void TreeServiceConstructsWinFormsControlTreeWithFrameworkMetadata()
	{
		using var form = new WinForms.Form { Name = "MainForm", Text = "Main", Width = 240, Height = 160 };
		var panel = new WinForms.Panel { Name = "ContentPanel", Width = 200, Height = 100 };
		var button = new WinForms.Button { Name = "SubmitButton", Text = "Submit", Width = 80, Height = 30 };
		panel.Controls.Add(button);
		form.Controls.Add(panel);

		using var treeService = new TreeService(new HashSet<string>
		{
			"Name",
			"Text",
			"Visible",
			"Enabled",
			"IsVisible",
			"IsEnabled",
			"Width",
			"Height",
		});
		treeService.Construct(form, null);

		var snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, new[] { "Name", "Text" });
		var buttonNode = snapshot.Nodes.Single(node => node.Properties.TryGetValue("Name", out var name) && string.Equals(name?.ToString(), "SubmitButton", StringComparison.Ordinal));

		Assert.AreEqual("WinForms", buttonNode.Framework);
		Assert.AreEqual("Button", buttonNode.TypeName);
		Assert.AreEqual("Submit", buttonNode.Properties["Text"]);
		Assert.AreEqual(true, buttonNode.Properties["Enabled"]);
		Assert.AreEqual(true, buttonNode.Properties["IsEnabled"]);
		Assert.True(buttonNode.Properties.ContainsKey("IsVisible"));
		Assert.GreaterOrEqual(snapshot.Nodes.Count, 3);
	}

	[Test]
	public void TreeServiceStitchesWinFormsElementHostToWpfChild()
	{
		using var form = new WinForms.Form { Name = "MainForm" };
		using var host = new ElementHost { Name = "WpfIsland" };
		host.Child = new WpfButton { Name = "HostedWpfButton", Content = "Hosted" };
		form.Controls.Add(host);

		using var treeService = new TreeService(new HashSet<string> { "Name", "Content" });
		treeService.Construct(form, null);

		var snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, new[] { "Name", "Content" });
		var hostNode = snapshot.Nodes.Single(node => node.Properties.TryGetValue("Name", out var name) && string.Equals(name?.ToString(), "WpfIsland", StringComparison.Ordinal));
		var wpfNode = snapshot.Nodes.Single(node => node.Properties.TryGetValue("Name", out var name) && string.Equals(name?.ToString(), "HostedWpfButton", StringComparison.Ordinal));

		Assert.AreEqual("WinForms", hostNode.Framework);
		Assert.AreEqual("WPF", wpfNode.Framework);
		Assert.AreEqual(hostNode.TargetId, wpfNode.ParentId);
		Assert.AreEqual("Hosted", wpfNode.Properties["Content"]);
	}

	[Test]
	public void TreeServiceStitchesWpfWindowsFormsHostToWinFormsChild()
	{
		var wpfRoot = new System.Windows.Controls.StackPanel { Name = "WpfRoot" };
		var winFormsButton = new WinForms.Button { Name = "HostedWinFormsButton", Text = "Hosted WinForms" };
		var host = new WindowsFormsHost { Name = "WinFormsHostIsland", Child = winFormsButton };
		wpfRoot.Children.Add(host);

		using var treeService = new TreeService(new HashSet<string> { "Name", "Text" });
		treeService.Construct(wpfRoot, null);

		var snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, new[] { "Name", "Text" });
		var hostNode = snapshot.Nodes.Single(node => node.Properties.TryGetValue("Name", out var name) && string.Equals(name?.ToString(), "WinFormsHostIsland", StringComparison.Ordinal));
		var buttonNode = snapshot.Nodes.Single(node => node.Properties.TryGetValue("Name", out var name) && string.Equals(name?.ToString(), "HostedWinFormsButton", StringComparison.Ordinal));

		Assert.AreEqual("WPF", hostNode.Framework);
		Assert.AreEqual("WinForms", buttonNode.Framework);
		Assert.AreEqual(hostNode.TargetId, buttonNode.ParentId);
		Assert.AreEqual("Hosted WinForms", buttonNode.Properties["Text"]);
	}

	[Test]
	public void WinFormsCommandsSupportClickTypeCheckAndScreenshot()
	{
		using var form = new WinForms.Form { Name = "MainForm", Width = 240, Height = 160 };
		var buttonClicked = false;
		var button = new WinForms.Button { Name = "SubmitButton", Text = "Submit", Width = 80, Height = 30 };
		var textBox = new WinForms.TextBox { Name = "Input", Text = "old", Width = 100 };
		var checkBox = new WinForms.CheckBox { Name = "Agree", Text = "Agree" };
		button.Click += (_, _) => buttonClicked = true;
		form.Controls.Add(button);
		form.Controls.Add(textBox);
		form.Controls.Add(checkBox);

		using var treeService = new TreeService(new HashSet<string>());
		treeService.Construct(form, null);
		var root = treeService.RootTreeItem!;

		object? clickResponse = null;
		ClickCommand.Process(
			new ClickCommandRequest(button.GetRefId().ToString(), "Left"),
			CreateCommand(response => clickResponse = response),
			root);

		object? typeResponse = null;
		TypeTextCommand.Process(
			new TypeTextCommandRequest("typed", textBox.GetRefId().ToString(), ClearFirst: true),
			CreateCommand(response => typeResponse = response),
			root);

		object? checkResponse = null;
		KnownOperationCommand.Process(
			new KnownOperationCommandRequest(checkBox.GetRefId().ToString(), "Check"),
			CreateCommand(response => checkResponse = response),
			root);

		object? screenshotResponse = null;
		ScreenshotCommand.Process(
			new ScreenshotCommandRequest("png", button.GetRefId().ToString()),
			CreateCommand(response => screenshotResponse = response),
			root);

		Assert.True(buttonClicked);
		AssertSuccess(clickResponse);
		Assert.AreEqual("typed", textBox.Text);
		AssertSuccess(typeResponse);
		Assert.True(checkBox.Checked);
		AssertSuccess(checkResponse);
		Assert.IsNotEmpty(((ScreenshotCommandResponse) screenshotResponse!).Base64Screenshot);
	}

	private static Command CreateCommand(Action<object> respond)
	{
		return new Command
		{
			Value = new { },
			Respond = response => respond(response),
			CheckHasResponded = () => false,
		};
	}

	private static void AssertSuccess(object? response)
	{
		Assert.IsInstanceOf<StandardIpcResponse>(response);
		Assert.AreEqual(true, ((StandardIpcResponse) response!).Success);
	}
}
