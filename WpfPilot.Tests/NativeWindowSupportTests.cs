namespace WpfPilot.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using WpfPilot.AppDriverPayload.Commands;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Tests.TestUtility;
using WpfPilot.Utility.WindowsAPI;
using WpfPilot.Utility.WpfUtility.Tree;
using Command = WpfPilot.Interop.NamedPipeServer.Command;
using WinForms = System.Windows.Forms;

[TestFixture]
public sealed class NativeWindowSupportTests
{
	[Test]
	public void NativeWindowTargetIdsAreHwndPrefixedAndParseable()
	{
		var handle = new IntPtr(0x1234ABCD);
		var targetId = NativeWindow.ToTargetId(handle);

		Assert.AreEqual("hwnd-0x000000001234ABCD", targetId);
		Assert.True(NativeWindow.IsNativeTargetId(targetId));
		Assert.True(NativeWindow.TryParseTargetId(targetId, out var parsedHandle));
		Assert.AreEqual(handle, parsedHandle);
		Assert.False(NativeWindow.IsNativeTargetId(Guid.NewGuid().ToString()));
		Assert.False(NativeWindow.TryParseTargetId("hwnd-not-hex", out _));
		Assert.AreEqual("Dialog", NativeWindow.MapTypeName("#32770"));
		Assert.AreEqual("TextBlock", NativeWindow.MapTypeName("Static"));
		Assert.AreEqual("TextBox", NativeWindow.MapTypeName("Edit"));
	}

	[Test]
	public void TreeServiceConstructsNativeMessageBoxTreeWithHwndIdsAndWin32Metadata()
	{
		const string caption = "WpfPilot native tree test";
		const string message = "Native message text";

		using var session = NativeMessageBoxSession.Show(message, caption, WinForms.MessageBoxButtons.OKCancel);
		using var treeService = new TreeService(new HashSet<string>
		{
			"Name",
			"Text",
			"Content",
			"ClassName",
			"ControlId",
			"IsVisible",
			"IsEnabled",
			"ActualWidth",
			"ActualHeight",
		});

		treeService.Construct(session.Root, null);

		var snapshot = VisualTreeSnapshot.FromNodes(treeService.AllNodes, new[] { "Text", "ControlId" });
		var dialog = snapshot.Nodes.Single(node => node.TypeName == "Dialog" && string.Equals(node.Properties["Text"]?.ToString(), caption, StringComparison.Ordinal));
		var messageNode = snapshot.Nodes.Single(node => node.TypeName == "TextBlock" && string.Equals(node.Properties["Text"]?.ToString(), message, StringComparison.Ordinal));
		var buttons = snapshot.Nodes.Where(node => node.TypeName == "Button").ToArray();

		Assert.AreEqual("Win32", dialog.Framework);
		Assert.True(dialog.TargetId.StartsWith("hwnd-0x", StringComparison.OrdinalIgnoreCase));
		Assert.AreEqual("#32770", dialog.Properties["ClassName"]);
		Assert.AreEqual(true, dialog.Properties["IsVisible"]);
		Assert.AreEqual(true, dialog.Properties["IsEnabled"]);
		Assert.Greater((int) dialog.Properties["ActualWidth"]!, 0);
		Assert.Greater((int) dialog.Properties["ActualHeight"]!, 0);
		Assert.AreEqual("Win32", messageNode.Framework);
		Assert.AreEqual(dialog.TargetId, messageNode.ParentId);
		Assert.True(buttons.Any(node => node.Properties["Text"]?.ToString()?.Contains("OK") == true));
		Assert.True(buttons.Any(node => node.Properties["Text"]?.ToString()?.Contains("Cancel") == true));
		Assert.True(dialog.ChildIds.All(id => id.StartsWith("hwnd-0x", StringComparison.OrdinalIgnoreCase)));
	}

	[Test]
	[Apartment(ApartmentState.STA)]
	public void NativeWindowCommandsResolveHwndTargetsAndDriveTextScreenshotAndFocus()
	{
		using var form = new WinForms.Form
		{
			Text = "WpfPilot native command test",
			Width = 320,
			Height = 160,
			StartPosition = WinForms.FormStartPosition.CenterScreen,
		};
		var textBox = new WinForms.TextBox
		{
			Text = "old",
			Width = 220,
			Left = 16,
			Top = 16,
		};
		form.Controls.Add(textBox);
		form.Show();

		try
		{
			WinForms.Application.DoEvents();
			var targetId = NativeWindow.ToTargetId(textBox.Handle);
			using var treeService = new TreeService(new HashSet<string> { "Text", "Handle", "ActualWidth", "ActualHeight" });
			treeService.Construct(new NativeWindow(textBox.Handle, form.Handle), null);
			var root = treeService.RootTreeItem!;

			object? focusResponse = null;
			FocusCommand.Process(
				new FocusCommandRequest(targetId),
				CreateCommand(response => focusResponse = response),
				root);
			AssertSuccess(focusResponse);

			object? typeResponse = null;
			TypeTextCommand.Process(
				new TypeTextCommandRequest("typed", targetId, ClearFirst: true),
				CreateCommand(response => typeResponse = response),
				root);
			AssertSuccess(typeResponse);
			Assert.AreEqual("typed", textBox.Text);

			object? setResponse = null;
			SetPropertyCommand.Process(
				new SetPropertyCommandRequest(targetId, "Text", WrappedArg<object>.Wrap("set via WM_SETTEXT")),
				CreateCommand(response => setResponse = response),
				root);
			AssertSuccess(setResponse);
			Assert.AreEqual("set via WM_SETTEXT", textBox.Text);

			object? screenshotResponse = null;
			ScreenshotCommand.Process(
				new ScreenshotCommandRequest("png", targetId),
				CreateCommand(response => screenshotResponse = response),
				root);
			AssertImage.IsValid(Convert.FromBase64String(((ScreenshotCommandResponse) screenshotResponse!).Base64Screenshot));
		}
		finally
		{
			form.Close();
		}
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

	private sealed class NativeMessageBoxSession : IDisposable
	{
		private readonly string caption;
		private readonly Thread thread;

		private NativeMessageBoxSession(string message, string caption, WinForms.MessageBoxButtons buttons)
		{
			this.caption = caption;
			this.thread = new Thread(() => WinForms.MessageBox.Show(message, caption, buttons))
			{
				IsBackground = true,
			};
			this.thread.SetApartmentState(ApartmentState.STA);
			this.thread.Start();
			Root = WaitForNativeDialog(caption);
		}

		public NativeWindow Root { get; }

		public static NativeMessageBoxSession Show(string message, string caption, WinForms.MessageBoxButtons buttons)
		{
			return new NativeMessageBoxSession(message, caption, buttons);
		}

		public void Dispose()
		{
			var root = FindNativeDialog(this.caption);
			if (root is not null && root.Exists)
			{
				var button = NativeWindowService.GetChildWindows(root)
					.FirstOrDefault(window => window.MappedTypeName == "Button");

				if (button is not null)
					NativeWindowService.Click(button, "Left");
				else
					User32.PostMessage(root.HandleValue, WindowsMessages.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
			}

			if (!this.thread.Join(TimeSpan.FromSeconds(2)))
				throw new InvalidOperationException($"Native message box `{this.caption}` did not close.");
		}

		private static NativeWindow WaitForNativeDialog(string caption)
		{
			var stopwatch = Stopwatch.StartNew();
			while (stopwatch.ElapsedMilliseconds < 5_000)
			{
				var dialog = FindNativeDialog(caption);
				if (dialog is not null)
					return dialog;

				Thread.Sleep(50);
			}

			throw new TimeoutException($"Timed out waiting for native dialog `{caption}`.");
		}

		private static NativeWindow? FindNativeDialog(string caption)
		{
			return NativeWindowService.GetRootWindowsForCurrentProcess()
				.FirstOrDefault(window => window.MappedTypeName == "Dialog" && string.Equals(window.Text, caption, StringComparison.Ordinal));
		}
	}
}
