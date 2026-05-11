namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfPilot.Contracts;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;
using WinForms = System.Windows.Forms;

internal static class ScreenshotCommand
{
	public static void Process(ScreenshotCommandRequest request, Command command, TreeItem appRoot)
	{
		string format = request.Format;
		string? targetIdString = request.TargetId;
		var base64Screenshot = CaptureBase64Screenshot(targetIdString, format, appRoot);

		if (string.IsNullOrEmpty(base64Screenshot))
		{
			if (!string.IsNullOrEmpty(targetIdString))
			{
				command.Respond(StandardIpcResponse.StaleElement());
				return;
			}

			throw new InvalidOperationException("Failed to take a screenshot.");
		}

		command.Respond(new ScreenshotCommandResponse(base64Screenshot));
	}

	internal static string? CaptureBase64Screenshot(string? targetIdString, string format, TreeItem appRoot)
	{
		if (targetIdString != null)
		{
			if (string.IsNullOrWhiteSpace(targetIdString))
				throw new InvalidOperationException($"Invalid TargetId: {targetIdString}");

			var target = TreeItem.GetTarget(appRoot, targetIdString);
			if (target is null)
			{
				return null;
			}

			if (target is NativeWindow nativeWindow)
				return Base64NativeWindowScreenshot(nativeWindow, format);

			if (target is NativeAutomationElement nativeAutomationElement)
				return Base64NativeAutomationScreenshot(nativeAutomationElement, format);

			if (target is WinForms.Control winFormsControl)
				return Base64WinFormsScreenshot(winFormsControl, format);

			var uiElement = target as UIElement;

			// Small hack: when the target is an `Application`, we screenshot the main window instead.
			if (target is Application)
				uiElement = Application.Current.MainWindow;

			// Try to fallback to a child, if we're still null.
			if (uiElement is null && target is DependencyObject dp)
				uiElement = FindBestCandidate(dp);

			if (uiElement is null)
				throw new InvalidOperationException("Screenshots are only supported on `UIElement`s.");

			return Base64Screenshot(uiElement, format);
		}
		else
		{
			if (Application.Current?.MainWindow is UIElement mainWindow)
				return Base64Screenshot(mainWindow, format);

			if (appRoot.Target is WinForms.Control rootWinFormsControl)
				return Base64WinFormsScreenshot(rootWinFormsControl, format);

			var childWinFormsControl = appRoot.Children.Select(x => x.Target).OfType<WinForms.Control>().FirstOrDefault();
			if (childWinFormsControl is not null)
				return Base64WinFormsScreenshot(childWinFormsControl, format);

			if (appRoot.Target is NativeWindow rootNativeWindow)
				return Base64NativeWindowScreenshot(rootNativeWindow, format);

			var childNativeWindow = appRoot.Children.Select(x => x.Target).OfType<NativeWindow>().FirstOrDefault();
			if (childNativeWindow is not null)
				return Base64NativeWindowScreenshot(childNativeWindow, format);

			return null;
		}
	}

	private static UIElement? FindBestCandidate(DependencyObject item)
	{
		UIElement? current = null;
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
		{
			if (VisualTreeHelper.GetChild(item, i) is UIElement child)
			{
				if (current == null)
					current = child;

				var totalChildArea = child.RenderSize.Height * child.RenderSize.Width;
				var totalCurrentArea = current.RenderSize.Height * current.RenderSize.Width;
				current = totalCurrentArea > totalChildArea ? current : child;
			}
		}

		// We could go further down the tree, but not worth the effort.
		return current;
	}

	// Modified from https://stackoverflow.com/a/55499170
	private static string Base64Screenshot(UIElement uiElement, string encoding)
	{
		var relativeBounds = VisualTreeHelper.GetDescendantBounds(uiElement);
		var areaWidth = uiElement.RenderSize.Width; // Cannot use relativeBounds.Width as this may be incorrect if a window is maximised.
		var areaHeight = uiElement.RenderSize.Height; // Cannot use relativeBounds.Height for same reason.
		var xLeft = relativeBounds.X;
		var xRight = xLeft + areaWidth;
		var yTop = relativeBounds.Y;
		var yBottom = yTop + areaHeight;
		var bitmap = new RenderTargetBitmap(
			pixelWidth: (int) Math.Round(xRight, MidpointRounding.AwayFromZero),
			pixelHeight: (int) Math.Round(yBottom, MidpointRounding.AwayFromZero),
			dpiX: 96,
			dpiY: 96,
			pixelFormat: PixelFormats.Default);

		// Render framework element to a bitmap. This works better than any screen-pixel-scraping methods which will pick up unwanted
		// artifacts such as the taskbar or another window covering the current window.
		var dv = new DrawingVisual();
		using (var ctx = dv.RenderOpen())
		{
			var vb = new VisualBrush(uiElement);
			ctx.DrawRectangle(vb, null, new Rect(new Point(xLeft, yTop), new Point(xRight, yBottom)));
		}

		bitmap.Render(dv);

		// Convert to base64.
		var encoder = AbstractEncoderFactoryBaseCoreDataMethodGeneratorFlyWeightSingletonNetBeans(encoding);
		encoder.Frames.Add(BitmapFrame.Create(bitmap));
		using (MemoryStream stream = new MemoryStream())
		{
			encoder.Save(stream);
			var bitmapBytes = stream.ToArray();
			return Convert.ToBase64String(bitmapBytes);
		}
	}

	private static string Base64WinFormsScreenshot(WinForms.Control control, string encoding)
	{
		var width = Math.Max(1, control.Width);
		var height = Math.Max(1, control.Height);

		using var bitmap = new Drawing.Bitmap(width, height);
		control.DrawToBitmap(bitmap, new Drawing.Rectangle(0, 0, width, height));
		using var stream = new MemoryStream();
		bitmap.Save(stream, GetDrawingImageFormat(encoding));
		return Convert.ToBase64String(stream.ToArray());
	}

	private static string Base64NativeWindowScreenshot(NativeWindow window, string encoding)
	{
		if (!NativeWindowService.TryGetBounds(window.HandleValue, out var bounds))
			throw new InvalidOperationException($"Failed to capture native window `{window.TargetId}`.");

		return Base64BoundsScreenshot(bounds, encoding);
	}

	private static string Base64NativeAutomationScreenshot(NativeAutomationElement element, string encoding)
	{
		if (!NativeWindowService.TryGetBounds(element, out var bounds))
			throw new InvalidOperationException($"Failed to capture UI Automation element `{element.TargetId}`.");

		return Base64BoundsScreenshot(bounds, encoding);
	}

	private static string Base64BoundsScreenshot(Drawing.Rectangle bounds, string encoding)
	{
		var width = Math.Max(1, bounds.Width);
		var height = Math.Max(1, bounds.Height);

		using var bitmap = new Drawing.Bitmap(width, height);
		using (var graphics = Drawing.Graphics.FromImage(bitmap))
			graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Drawing.Size(width, height));

		using var stream = new MemoryStream();
		bitmap.Save(stream, GetDrawingImageFormat(encoding));
		return Convert.ToBase64String(stream.ToArray());
	}

	private static BitmapEncoder AbstractEncoderFactoryBaseCoreDataMethodGeneratorFlyWeightSingletonNetBeans(string? format)
	{
		return format switch
		{
			"png" => new PngBitmapEncoder(),
			"bmp" => new BmpBitmapEncoder(),
			"gif" => new GifBitmapEncoder(),
			"jpg" or "jpeg" => new JpegBitmapEncoder(),
			_ => throw new ArgumentException($"Unsupported format: {format}"),
		};
	}

	private static DrawingImaging.ImageFormat GetDrawingImageFormat(string? format)
	{
		return format switch
		{
			"png" => DrawingImaging.ImageFormat.Png,
			"bmp" => DrawingImaging.ImageFormat.Bmp,
			"gif" => DrawingImaging.ImageFormat.Gif,
			"jpg" or "jpeg" => DrawingImaging.ImageFormat.Jpeg,
			_ => throw new ArgumentException($"Unsupported format: {format}"),
		};
	}
}
