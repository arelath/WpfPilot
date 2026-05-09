namespace WpfPilot.Interop;

using System;
using Newtonsoft.Json.Serialization;

internal sealed class CrossRuntimeSerializationBinder : ISerializationBinder
{
	public void BindToName(Type serializedType, out string? assemblyName, out string? typeName)
	{
		DefaultBinder.BindToName(serializedType, out assemblyName, out typeName);
	}

	public Type BindToType(string? assemblyName, string typeName)
	{
		var normalizedAssemblyName = NormalizeCoreLibraryName(assemblyName);
		var normalizedTypeName = NormalizeCoreLibraryName(typeName);
		return DefaultBinder.BindToType(normalizedAssemblyName, normalizedTypeName);
	}

	private static string? NormalizeCoreLibraryName(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
			return value;

		var normalizedValue = value!;
		return normalizedValue
			.Replace("System.Private.CoreLib", CurrentCoreLibraryName)
			.Replace("mscorlib", CurrentCoreLibraryName);
	}

	public static CrossRuntimeSerializationBinder Instance { get; } = new CrossRuntimeSerializationBinder();

	private static ISerializationBinder DefaultBinder { get; } = new DefaultSerializationBinder();
	private static string CurrentCoreLibraryName { get; } = typeof(object).Assembly.GetName().Name!;
}
