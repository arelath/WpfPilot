namespace WpfPilot.WinFormsExampleApp;

using System;
using System.Drawing;
using System.Windows.Forms;

public sealed class ModalDialogForm : Form
{
	public ModalDialogForm(Action<string> reportStatus)
	{
		Name = "ModalDialogForm";
		Text = "WinForms Modal Dialog";
		StartPosition = FormStartPosition.CenterParent;
		ClientSize = new Size(380, 200);
		MinimizeBox = false;
		MaximizeBox = false;

		var contentPanel = new TableLayoutPanel
		{
			Name = "ModalContentPanel",
			Dock = DockStyle.Fill,
			Padding = new Padding(16),
			ColumnCount = 1,
			RowCount = 4,
		};
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		contentPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

		var titleLabel = new Label
		{
			Name = "ModalTitleLabel",
			Text = "Modal dialog",
			AutoSize = true,
			Font = new Font(Font.FontFamily, 12, FontStyle.Bold),
			Margin = new Padding(0, 0, 0, 12),
		};

		var inputTextBox = new TextBox
		{
			Name = "ModalInputTextBox",
			Width = 260,
			Margin = new Padding(0, 0, 0, 12),
		};

		var okButton = new Button
		{
			Name = "ModalOkButton",
			Text = "OK",
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 12),
		};
		okButton.Click += (_, _) =>
		{
			reportStatus($"ModalDialog accepted: {inputTextBox.Text}");
			DialogResult = DialogResult.OK;
			Close();
		};

		contentPanel.Controls.Add(titleLabel, 0, 0);
		contentPanel.Controls.Add(inputTextBox, 0, 1);
		contentPanel.Controls.Add(okButton, 0, 2);
		Controls.Add(contentPanel);
		AcceptButton = okButton;
	}
}
