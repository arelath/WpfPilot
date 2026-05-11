namespace WpfPilot;

using System;

public static class SystemDialogExtensions
{
	public static AppDriver HandleFileDialog(this AppDriver appDriver, string filePath, int timeoutMs = 10_000)
	{
		_ = appDriver ?? throw new ArgumentNullException(nameof(appDriver));
		if (string.IsNullOrWhiteSpace(filePath))
			throw new ArgumentException("File path is required.", nameof(filePath));

		var dialog = appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs);
		dialog.SetProperty("FileName", filePath);
		dialog.AcceptDialog();
		return appDriver;
	}

	public static AppDriver AcceptDialog(this AppDriver appDriver, int timeoutMs = 10_000)
	{
		_ = appDriver ?? throw new ArgumentNullException(nameof(appDriver));

		appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs)
			.AcceptDialog();
		return appDriver;
	}

	public static AppDriver CancelDialog(this AppDriver appDriver, int timeoutMs = 10_000)
	{
		_ = appDriver ?? throw new ArgumentNullException(nameof(appDriver));

		appDriver.GetElement(x => x.TypeName == "Dialog", timeoutMs)
			.CancelDialog();
		return appDriver;
	}
}
