namespace WpfPilot.Cli.Configuration;

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

public static class CliDefaultsStore
{
	public const string FileName = "WpfPilot.Cli.Defaults.json";

	public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

	public static JsonSerializerOptions SerializationOptions => JsonOptions;

	public static CliDefaults LoadOrCreate()
	{
		return LoadOrCreate(DefaultPath);
	}

	public static CliDefaults LoadOrCreate(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw new CliDefaultsException("Defaults path must not be empty.");

		if (!File.Exists(path))
			CreateNew(path);

		return LoadExisting(path);
	}

	public static string Serialize(CliDefaults defaults)
	{
		return JsonSerializer.Serialize(defaults, JsonOptions);
	}

	public static JsonObject CreateBuiltInDocument()
	{
		return JsonSerializer.SerializeToNode(CliDefaults.CreateBuiltIn(), JsonOptions) as JsonObject
			?? throw new CliDefaultsException("Could not create built-in defaults document.");
	}

	public static JsonObject LoadOrCreateDocument(string path)
	{
		LoadOrCreate(path);
		return ReadDocument(path);
	}

	public static void ValidateDocument(JsonObject document)
	{
		_ = document ?? throw new ArgumentNullException(nameof(document));

		CliDefaults defaults;
		try
		{
			defaults = document.Deserialize<CliDefaults>(JsonOptions)
				?? throw new CliDefaultsException("Defaults file must contain a JSON object.");
		}
		catch (JsonException ex)
		{
			throw new CliDefaultsException($"Defaults document has an invalid value: {ex.Message}", ex);
		}

		CliDefaultsValidation.Validate(defaults);
	}

	public static void WriteAtomic(string path, JsonObject document)
	{
		_ = document ?? throw new ArgumentNullException(nameof(document));
		EnsureDirectory(path);

		var directory = Path.GetDirectoryName(path);
		var tempPath = Path.Combine(
			string.IsNullOrEmpty(directory) ? Directory.GetCurrentDirectory() : directory,
			$"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

		try
		{
			File.WriteAllText(tempPath, document.ToJsonString(JsonOptions), Utf8NoBom);
			File.Move(tempPath, path, overwrite: true);
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not update defaults file `{path}`: {ex.Message}", ex);
		}
		finally
		{
			try
			{
				if (File.Exists(tempPath))
					File.Delete(tempPath);
			}
			catch (Exception ex) when (IsFileException(ex))
			{
			}
		}
	}

	public static void Reset(string path)
	{
		WriteAtomic(path, CreateBuiltInDocument());
	}

	private static CliDefaults LoadExisting(string path)
	{
		string json;
		try
		{
			json = File.ReadAllText(path, Utf8NoBom);
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not read defaults file `{path}`: {ex.Message}", ex);
		}

		JsonObject root;
		try
		{
			var node = JsonNode.Parse(json);
			root = node as JsonObject ?? throw new CliDefaultsException("Defaults file must contain a JSON object.");
		}
		catch (JsonException ex)
		{
			throw new CliDefaultsException($"Defaults file `{path}` is not valid JSON: {ex.Message}", ex);
		}

		var defaultNode = CreateBuiltInDocument();
		var changed = AddMissingProperties(root, defaultNode);

		CliDefaults defaults;
		try
		{
			defaults = root.Deserialize<CliDefaults>(JsonOptions)
				?? throw new CliDefaultsException("Defaults file must contain a JSON object.");
		}
		catch (JsonException ex)
		{
			throw new CliDefaultsException($"Defaults file `{path}` has an invalid value: {ex.Message}", ex);
		}

		CliDefaultsValidation.Validate(defaults);

		if (changed)
			TryWriteText(path, root.ToJsonString(JsonOptions));

		return defaults;
	}

	private static void CreateNew(string path)
	{
		EnsureDirectory(path);

		try
		{
			using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
			using var writer = new StreamWriter(stream, Utf8NoBom);
			writer.Write(Serialize(CliDefaults.CreateBuiltIn()));
		}
		catch (IOException) when (File.Exists(path))
		{
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not create defaults file `{path}`: {ex.Message}", ex);
		}
	}

	private static bool AddMissingProperties(JsonObject target, JsonObject defaults)
	{
		var changed = false;
		foreach (var pair in defaults)
		{
			if (!target.TryGetPropertyValue(pair.Key, out var targetValue))
			{
				target[pair.Key] = pair.Value?.DeepClone();
				changed = true;
				continue;
			}

			if (targetValue is JsonObject targetObject && pair.Value is JsonObject defaultObject)
				changed |= AddMissingProperties(targetObject, defaultObject);
		}

		return changed;
	}

	private static void WriteText(string path, string text)
	{
		try
		{
			File.WriteAllText(path, text, Utf8NoBom);
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not update defaults file `{path}`: {ex.Message}", ex);
		}
	}

	private static JsonObject ReadDocument(string path)
	{
		string json;
		try
		{
			json = File.ReadAllText(path, Utf8NoBom);
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not read defaults file `{path}`: {ex.Message}", ex);
		}

		try
		{
			return JsonNode.Parse(json) as JsonObject
				?? throw new CliDefaultsException("Defaults file must contain a JSON object.");
		}
		catch (JsonException ex)
		{
			throw new CliDefaultsException($"Defaults file `{path}` is not valid JSON: {ex.Message}", ex);
		}
	}

	private static void EnsureDirectory(string path)
	{
		var directory = Path.GetDirectoryName(path);
		if (string.IsNullOrEmpty(directory))
			return;

		try
		{
			Directory.CreateDirectory(directory);
		}
		catch (Exception ex) when (IsFileException(ex))
		{
			throw new CliDefaultsException($"Could not create defaults directory `{directory}`: {ex.Message}", ex);
		}
	}

	private static void TryWriteText(string path, string text)
	{
		try
		{
			WriteText(path, text);
		}
		catch (CliDefaultsException)
		{
		}
	}

	private static bool IsFileException(Exception ex)
	{
		return ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException;
	}

	private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
	};
}
