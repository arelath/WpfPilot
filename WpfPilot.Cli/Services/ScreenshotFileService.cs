namespace WpfPilot.Cli.Services;

using System;
using System.IO;

public sealed class ScreenshotFileService
{
	public ScreenshotResult CreateResult(string base64Screenshot, ScreenshotFileOptions options)
	{
		_ = base64Screenshot ?? throw new ArgumentNullException(nameof(base64Screenshot));
		_ = options ?? throw new ArgumentNullException(nameof(options));

		var bytes = Convert.FromBase64String(base64Screenshot);
		string? fullPath = null;
		if (!string.IsNullOrWhiteSpace(options.OutputPath))
		{
			fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.OutputPath));
			var directory = Path.GetDirectoryName(fullPath);
			if (!string.IsNullOrEmpty(directory))
				Directory.CreateDirectory(directory);

			File.WriteAllBytes(fullPath, bytes);
		}

		var dimensions = ImageDimensions.TryRead(bytes, options.ImageFormat);
		return new ScreenshotResult(
			options.TargetId,
			options.ImageFormat,
			fullPath,
			options.IncludeBase64 || fullPath is null ? base64Screenshot : null,
			dimensions.Width,
			dimensions.Height,
			bytes.Length);
	}

	private static class ImageDimensions
	{
		public static (int? Width, int? Height) TryRead(byte[] bytes, string format)
		{
			try
			{
				return format.ToLowerInvariant() switch
				{
					"png" => bytes.Length >= 24 && bytes[0] == 0x89 && bytes[1] == 0x50 ?
						(ReadBigEndianInt32(bytes, 16), ReadBigEndianInt32(bytes, 20)) :
						(null, null),
					"gif" => bytes.Length >= 10 ?
						(ReadLittleEndianUInt16(bytes, 6), ReadLittleEndianUInt16(bytes, 8)) :
						(null, null),
					"bmp" => bytes.Length >= 26 ?
						(ReadLittleEndianInt32(bytes, 18), ReadLittleEndianInt32(bytes, 22)) :
						(null, null),
					"jpg" or "jpeg" => ReadJpeg(bytes),
					_ => (null, null),
				};
			}
			catch
			{
				return (null, null);
			}
		}

		private static (int? Width, int? Height) ReadJpeg(byte[] bytes)
		{
			if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
				return (null, null);

			var index = 2;
			while (index + 9 < bytes.Length)
			{
				if (bytes[index] != 0xFF)
					return (null, null);

				var marker = bytes[index + 1];
				var segmentLength = ReadBigEndianUInt16(bytes, index + 2);
				if (marker is >= 0xC0 and <= 0xC3)
					return (ReadBigEndianUInt16(bytes, index + 7), ReadBigEndianUInt16(bytes, index + 5));

				index += 2 + segmentLength;
			}

			return (null, null);
		}

		private static int ReadBigEndianInt32(byte[] bytes, int offset)
		{
			return bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3];
		}

		private static int ReadBigEndianUInt16(byte[] bytes, int offset)
		{
			return bytes[offset] << 8 | bytes[offset + 1];
		}

		private static int ReadLittleEndianInt32(byte[] bytes, int offset)
		{
			return bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24;
		}

		private static int ReadLittleEndianUInt16(byte[] bytes, int offset)
		{
			return bytes[offset] | bytes[offset + 1] << 8;
		}
	}
}

public sealed record ScreenshotFileOptions(string? TargetId, string ImageFormat, string? OutputPath, bool IncludeBase64);

public sealed record ScreenshotResult(
	string? TargetId,
	string Format,
	string? Path,
	string? Base64,
	int? Width,
	int? Height,
	int ByteCount);
