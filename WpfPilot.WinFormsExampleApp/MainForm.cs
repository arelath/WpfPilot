namespace WpfPilot.WinFormsExampleApp;

using System.Drawing;
using System.IO;
using System.Windows.Forms;

public sealed class MainForm : Form
{
	public MainForm()
	{
		Name = "MainForm";
		Text = "Pure WinForms Example";
		StartPosition = FormStartPosition.CenterScreen;
		ClientSize = new Size(520, 300);
		MinimumSize = new Size(420, 260);

		var contentPanel = new TableLayoutPanel
		{
			Name = "ContentPanel",
			Dock = DockStyle.Fill,
			Padding = new Padding(16),
			ColumnCount = 1,
			RowCount = 8,
		};
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

		var titleLabel = new Label
		{
			Name = "TitleLabel",
			Text = "Pure WinForms Example",
			AutoSize = true,
			Font = new Font(Font.FontFamily, 14, FontStyle.Bold),
			Margin = new Padding(0, 0, 0, 12),
		};

		var statusLabel = new Label
		{
			Name = "StatusLabel",
			Text = "Ready",
			AutoSize = true,
			Margin = new Padding(0),
		};

		var inputTextBox = new TextBox
		{
			Name = "InputTextBox",
			Width = 260,
			Margin = new Padding(0, 0, 0, 12),
		};
		inputTextBox.TextChanged += (_, _) =>
		{
			statusLabel.Text = $"InputTextBox_TextChanged: {inputTextBox.Text}";
		};

		var agreeCheckBox = new CheckBox
		{
			Name = "AgreeCheckBox",
			Text = "Agree",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		agreeCheckBox.CheckedChanged += (_, _) =>
		{
			statusLabel.Text = agreeCheckBox.Checked
				? "AgreeCheckBox_CheckedChanged: checked"
				: "AgreeCheckBox_CheckedChanged: unchecked";
		};

		var submitButton = new Button
		{
			Name = "SubmitButton",
			Text = "Submit",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		submitButton.Click += (_, _) =>
		{
			statusLabel.Text = "SubmitButton_Click event triggered.";
		};

		var openModelessWindowsButton = new Button
		{
			Name = "OpenModelessWindowsButton",
			Text = "Open modeless windows",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		openModelessWindowsButton.Click += (_, _) =>
		{
			ShowSecondaryForm("One", statusLabel);
			ShowSecondaryForm("Two", statusLabel);
			statusLabel.Text = "Modeless windows opened.";
		};

		var openModalDialogButton = new Button
		{
			Name = "OpenModalDialogButton",
			Text = "Open modal dialog",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		openModalDialogButton.Click += (_, _) =>
		{
			BeginInvoke(new MethodInvoker(() =>
			{
				using var dialog = new ModalDialogForm(message => statusLabel.Text = message);
				dialog.ShowDialog(this);
			}));
		};

		var openFileDialogButton = new Button
		{
			Name = "OpenFileDialogButton",
			Text = "Open file dialog",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		openFileDialogButton.Click += (_, _) =>
		{
			using var dialog = new OpenFileDialog
			{
				Title = "WpfPilot WinForms Open File",
				CheckFileExists = true,
				Multiselect = false,
			};

			var result = dialog.ShowDialog(this);
			statusLabel.Text = result == DialogResult.OK
				? $"Opened file: {Path.GetFileName(dialog.FileName)}"
				: "Open file dialog canceled.";
		};

		contentPanel.Controls.Add(titleLabel, 0, 0);
		contentPanel.Controls.Add(inputTextBox, 0, 1);
		contentPanel.Controls.Add(agreeCheckBox, 0, 2);
		contentPanel.Controls.Add(submitButton, 0, 3);
		contentPanel.Controls.Add(openModelessWindowsButton, 0, 4);
		contentPanel.Controls.Add(openModalDialogButton, 0, 5);
		contentPanel.Controls.Add(openFileDialogButton, 0, 6);
		contentPanel.Controls.Add(statusLabel, 0, 7);
		Controls.Add(contentPanel);
	}

	private void ShowSecondaryForm(string suffix, Label statusLabel)
	{
		var form = new SecondaryForm(suffix, message => statusLabel.Text = message);
		form.Show(this);
	}
}
