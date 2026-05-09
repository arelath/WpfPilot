namespace WpfPilot.Cli.Tests;

using System;
using System.IO;
using NUnit.Framework;
using WpfPilot.Cli.Targeting;

[TestFixture]
public sealed class ProcessNameCacheTests
{
	[Test]
	public void StoresAndReadsPidByProcessName()
	{
		var path = CreateTempCachePath();
		try
		{
			var cache = new FileProcessNameCache(path);

			cache.Set("Sage", 1234);

			Assert.AreEqual(1234, new FileProcessNameCache(path).TryGet("sage"));
			Assert.AreEqual(1234, new FileProcessNameCache(path).TryGet("SAGE"));
		}
		finally
		{
			DeleteTempCache(path);
		}
	}

	[Test]
	public void RemoveDeletesCachedPid()
	{
		var path = CreateTempCachePath();
		try
		{
			var cache = new FileProcessNameCache(path);
			cache.Set("Sage", 1234);

			cache.Remove("Sage");

			Assert.IsNull(new FileProcessNameCache(path).TryGet("Sage"));
		}
		finally
		{
			DeleteTempCache(path);
		}
	}

	[Test]
	public void InvalidJsonIsIgnoredAndCanBeReplaced()
	{
		var path = CreateTempCachePath();
		try
		{
			File.WriteAllText(path, "{");
			var cache = new FileProcessNameCache(path);

			Assert.IsNull(cache.TryGet("Sage"));

			cache.Set("Sage", 1234);

			Assert.AreEqual(1234, new FileProcessNameCache(path).TryGet("Sage"));
		}
		finally
		{
			DeleteTempCache(path);
		}
	}

	private static string CreateTempCachePath()
	{
		var directory = Path.Combine(Path.GetTempPath(), "WpfPilot.Cli.Tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		return Path.Combine(directory, FileProcessNameCache.FileName);
	}

	private static void DeleteTempCache(string path)
	{
		var directory = Path.GetDirectoryName(path);
		if (directory is not null && Directory.Exists(directory))
			Directory.Delete(directory, recursive: true);
	}
}
