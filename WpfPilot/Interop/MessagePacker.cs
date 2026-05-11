namespace WpfPilot.Interop;

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class MessagePacker
{
	private const int LengthPrefixByteCount = sizeof(int);
	private const int MaxFrameLength = 512 * 1024 * 1024;

	public static byte[] Pack(object? message)
	{
		return Compress(JsonConvert.SerializeObject(message, Instance));
	}

	public static dynamic Unpack(byte[] rawMessage)
	{
		return JsonConvert.DeserializeObject(Decompress(rawMessage), Instance)!;
	}

	public static void WriteFrame(Stream stream, object? message)
	{
		_ = stream ?? throw new ArgumentNullException(nameof(stream));

		var payload = Pack(message);
		var lengthBytes = BitConverter.GetBytes(payload.Length);
		stream.Write(lengthBytes, 0, lengthBytes.Length);
		stream.Write(payload, 0, payload.Length);
		stream.Flush();
	}

	public static async Task WriteFrameAsync(Stream stream, object? message)
	{
		_ = stream ?? throw new ArgumentNullException(nameof(stream));

		var payload = Pack(message);
		var lengthBytes = BitConverter.GetBytes(payload.Length);
		await stream.WriteAsync(lengthBytes, 0, lengthBytes.Length).ConfigureAwait(false);
		await stream.WriteAsync(payload, 0, payload.Length).ConfigureAwait(false);
		await stream.FlushAsync().ConfigureAwait(false);
	}

	public static MessageFrame ReadFrame(Stream stream)
	{
		_ = stream ?? throw new ArgumentNullException(nameof(stream));

		var payload = ReadFramePayload(stream);
		return payload is null ? MessageFrame.None : MessageFrame.FromMessage(Unpack(payload));
	}

	public static async Task<MessageFrame> ReadFrameAsync(Stream stream)
	{
		_ = stream ?? throw new ArgumentNullException(nameof(stream));

		var payload = await ReadFramePayloadAsync(stream).ConfigureAwait(false);
		return payload is null ? MessageFrame.None : MessageFrame.FromMessage(Unpack(payload));
	}

	public static T ConvertTo<T>(object message)
	{
		return (T) ConvertTo(message, typeof(T));
	}

	public static object ConvertTo(object message, Type targetType)
	{
		_ = targetType ?? throw new ArgumentNullException(nameof(targetType));
		if (message is not null && targetType.IsInstanceOfType(message))
			return message;

		var serializer = JsonSerializer.Create(Instance);
		var token = message is JToken jToken ?
			jToken.DeepClone() :
			JToken.FromObject(message, serializer);

		if (token is JObject jObject)
			jObject.Remove("$type");

		return token.ToObject(targetType, serializer)!;
	}

	private static byte[] Compress(string uncompressedString)
	{
		using (var uncompressedStream = new MemoryStream(Encoding.UTF8.GetBytes(uncompressedString)))
		{
			using var compressedStream = new MemoryStream();
			using (var compressorStream = new DeflateStream(compressedStream, CompressionLevel.Optimal, true))
			{
				uncompressedStream.CopyTo(compressorStream);
			}

			return compressedStream.ToArray();
		}
	}

	private static string Decompress(byte[] compressedBytes)
	{
		byte[] decompressedBytes;
		var compressedStream = new MemoryStream(compressedBytes);

		using (var decompressorStream = new DeflateStream(compressedStream, CompressionMode.Decompress))
		{
			using var decompressedStream = new MemoryStream();
			decompressorStream.CopyTo(decompressedStream);
			decompressedBytes = decompressedStream.ToArray();
		}

		return Encoding.UTF8.GetString(decompressedBytes);
	}

	private static byte[]? ReadFramePayload(Stream stream)
	{
		var lengthBytes = ReadExact(stream, LengthPrefixByteCount);
		if (lengthBytes is null)
			return null;

		var length = BitConverter.ToInt32(lengthBytes, 0);
		ValidateFrameLength(length);
		return ReadExact(stream, length) ?? throw new EndOfStreamException("The pipe disconnected before the full message frame was read.");
	}

	private static async Task<byte[]?> ReadFramePayloadAsync(Stream stream)
	{
		var lengthBytes = await ReadExactAsync(stream, LengthPrefixByteCount).ConfigureAwait(false);
		if (lengthBytes is null)
			return null;

		var length = BitConverter.ToInt32(lengthBytes, 0);
		ValidateFrameLength(length);
		return await ReadExactAsync(stream, length).ConfigureAwait(false) ??
			throw new EndOfStreamException("The pipe disconnected before the full message frame was read.");
	}

	private static byte[]? ReadExact(Stream stream, int count)
	{
		var buffer = new byte[count];
		var offset = 0;
		while (offset < count)
		{
			var read = stream.Read(buffer, offset, count - offset);
			if (read == 0)
			{
				if (offset == 0)
					return null;

				throw new EndOfStreamException("The pipe disconnected in the middle of a message frame.");
			}

			offset += read;
		}

		return buffer;
	}

	private static async Task<byte[]?> ReadExactAsync(Stream stream, int count)
	{
		var buffer = new byte[count];
		var offset = 0;
		while (offset < count)
		{
			var read = await stream.ReadAsync(buffer, offset, count - offset).ConfigureAwait(false);
			if (read == 0)
			{
				if (offset == 0)
					return null;

				throw new EndOfStreamException("The pipe disconnected in the middle of a message frame.");
			}

			offset += read;
		}

		return buffer;
	}

	private static void ValidateFrameLength(int length)
	{
		if (length <= 0)
			throw new InvalidDataException($"Invalid message frame length: {length}.");

		if (length > MaxFrameLength)
			throw new InvalidDataException($"Message frame length {length} exceeds the limit of {MaxFrameLength} bytes.");
	}

	public readonly struct MessageFrame
	{
		private MessageFrame(bool hasFrame, object? message)
		{
			HasFrame = hasFrame;
			Message = message;
		}

		public bool HasFrame { get; }

		public object? Message { get; }

		public static MessageFrame None => new(false, null);

		public static MessageFrame FromMessage(object? message)
		{
			return new MessageFrame(true, message);
		}
	}

	private static JsonSerializerSettings Instance { get; } = new JsonSerializerSettings
	{
		ContractResolver = new RobustContractResolver(),
		ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,

		// Include type information so we can deserialize to the correct type. Otherwise we could get a long when we wanted an int, etc.
		TypeNameHandling = TypeNameHandling.All,
		SerializationBinder = CrossRuntimeSerializationBinder.Instance,

		// Some apps have a deep object graph.
		MaxDepth = 1000,
	};
}
