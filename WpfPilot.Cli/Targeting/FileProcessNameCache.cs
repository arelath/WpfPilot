namespace WpfPilot.Cli.Targeting;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class FileProcessNameCache : IProcessNameCache
{
	public const string FileName = "WpfPilot.Cli.ProcessCache.json";

	public FileProcessNameCache(string? path = null)
	{
		Path = path ?? DefaultPath;
	}

	public static string DefaultPath => System.IO.Path.Combine(AppContext.BaseDirectory, FileName);

	public int? TryGet(string processName)
	{
		var entries = TryRead();
		if (entries.ProcessNames.TryGetValue(NormalizeKey(processName), out var pid))
			return pid;

		return null;
	}

	public void Set(string processName, int pid)
	{
		var entries = TryRead();
		entries.ProcessNames[NormalizeKey(processName)] = pid;
		TryWrite(entries);
	}

	public void Remove(string processName)
	{
		var entries = TryRead();
		if (!entries.ProcessNames.Remove(NormalizeKey(processName)))
			return;

		TryWrite(entries);
	}

	private ProcessNameCacheDocument TryRead()
	{
		try
		{
			if (!File.Exists(Path))
				return new ProcessNameCacheDocument();

			return JsonSerializer.Deserialize<ProcessNameCacheDocument>(File.ReadAllText(Path, Utf8NoBom), JsonOptions)
				?? new ProcessNameCacheDocument();
		}
		catch (Exception ex) when (IsFileOrJsonException(ex))
		{
			return new ProcessNameCacheDocument();
		}
	}

	private void TryWrite(ProcessNameCacheDocument entries)
	{
		try
		{
			var directory = System.IO.Path.GetDirectoryName(Path);
			if (!string.IsNullOrEmpty(directory))
				Directory.CreateDirectory(directory);

			File.WriteAllText(Path, JsonSerializer.Serialize(entries, JsonOptions), Utf8NoBom);
		}
		catch (Exception ex) when (IsFileOrJsonException(ex))
		{
		}
	}

	private static string NormalizeKey(string processName)
	{
		return processName.Trim().ToLowerInvariant();
	}

	private static bool IsFileOrJsonException(Exception ex)
	{
		return ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException or JsonException;
	}

	private string Path { get; }

	private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
	};

	private sealed class ProcessNameCacheDocument
	{
		public int SchemaVersion { get; set; } = 1;
		public Dictionary<string, int> ProcessNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
	}
}
