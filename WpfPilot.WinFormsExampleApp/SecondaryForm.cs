namespace WpfPilot.WinFormsExampleApp;

using System;
using System.Drawing;
using System.Windows.Forms;

public sealed class SecondaryForm : Form
{
	public SecondaryForm(string suffix, Action<string> reportStatus)
	{
		Name = $"SecondaryForm{suffix}";
		Text = $"Secondary Window {suffix}";
		StartPosition = FormStartPosition.CenterParent;
		ClientSize = new Size(360, 180);

		var contentPanel = new FlowLayoutPanel
		{
			Name = $"SecondaryContentPanel{suffix}",
			Dock = DockStyle.Fill,
			FlowDirection = FlowDirection.TopDown,
			Padding = new Padding(16),
			WrapContents = false,
		};

		var titleLabel = new Label
		{
			Name = $"SecondaryTitle{suffix}",
			Text = $"Secondary Window {suffix}",
			AutoSize = true,
			Font = new Font(Font.FontFamily, 12, FontStyle.Bold),
			Margin = new Padding(0, 0, 0, 12),
		};

		var statusLabel = new Label
		{
			Name = $"SecondaryStatus{suffix}",
			Text = $"SecondaryForm{suffix} ready.",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};

		var actionButton = new Button
		{
			Name = $"SecondaryButton{suffix}",
			Text = $"Click {suffix}",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		actionButton.Click += (_, _) =>
		{
			var message = $"SecondaryForm{suffix} button clicked.";
			statusLabel.Text = message;
			reportStatus(message);
		};

		contentPanel.Controls.Add(titleLabel);
		contentPanel.Controls.Add(statusLabel);
		contentPanel.Controls.Add(actionButton);
		Controls.Add(contentPanel);
	}
}
