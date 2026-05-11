namespace WpfPilot.Utility.WpfUtility;

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Dynamic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using Newtonsoft.Json.Linq;
using WpfPilot.Utility.WpfUtility.Helpers;
using WinForms = System.Windows.Forms;

internal static class PropInfo
{
	private static readonly Attribute[] getAllPropertiesAttributeFilter = { PropertyFilterAttribute.Default };

	public static IReadOnlyList<SnapshotProperty> GetSnapshotProperties(object? obj, ISet<string> propNames)
	{
		if (obj is null || propNames.Count == 0)
			return new SnapshotProperty[0];

		var properties = new List<SnapshotProperty>(propNames.Count);
		var addedPropertyNames = new HashSet<string>(StringComparer.Ordinal);

		AddDescriptorProperties(obj, propNames, properties, addedPropertyNames);
		AddDefaultStyleKey(obj, propNames, properties, addedPropertyNames);
		AddExtendedProperties(obj, propNames, properties, addedPropertyNames);

		return properties;
	}

	public static bool HasProperty(object obj, string propertyName)
	{
		if (obj is null)
			return false;

		if (obj is ExpandoObject expandoObject)
			return ((IDictionary<string, object?>) expandoObject).ContainsKey(propertyName);

		if (obj is IDictionary<string, object?> genericDictionary)
			return genericDictionary.ContainsKey(propertyName);

		if (obj is IDictionary dictionary)
			return dictionary.Contains(propertyName);

		if (obj is JObject jObject)
			return jObject.ContainsKey(propertyName);

		return obj.GetType().GetProperty(propertyName) != null;
	}

	public static object? GetPropertyValue(object obj, string propertyName)
	{
		if (obj is null)
			return null;

		if (obj is ExpandoObject expandoObject)
		{
			((IDictionary<string, object?>) expandoObject).TryGetValue(propertyName, out var result);
			return result;
		}

		if (obj is IDictionary<string, object?> genericDictionary)
		{
			genericDictionary.TryGetValue(propertyName, out var result);
			return result;
		}

		if (obj is IDictionary dictionary)
			return dictionary.Contains(propertyName) ? dictionary[propertyName] : null;

		if (obj is JObject jObject)
			return jObject.TryGetValue(propertyName, StringComparison.Ordinal, out var value) ? value : null;

		var property = obj.GetType().GetProperty(propertyName);
		return property is null || property.GetIndexParameters().Length != 0 ? null : property.GetValue(obj);
	}

	private static void AddDescriptorProperties(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		foreach (var property in GetAllProperties(obj, getAllPropertiesAttributeFilter))
		{
			if (!propNames.Contains(property.Name))
				continue;

			AddProperty(properties, addedPropertyNames, property.Name, () => ReadPropertyValue(obj, property));
		}
	}

	private static object? ReadPropertyValue(object obj, PropertyDescriptor property)
	{
		if (obj is DependencyObject dependencyObject)
		{
			var dependencyProperty = DependencyPropertyDescriptor.FromProperty(property)?.DependencyProperty;
			if (dependencyProperty is not null)
				return dependencyObject.GetValue(dependencyProperty);
		}

		return property.GetValue(obj);
	}

	private static void AddDefaultStyleKey(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		const string propertyName = "DefaultStyleKey";
		if (!propNames.Contains(propertyName) || obj is not DependencyObject dependencyObject || obj is not (FrameworkElement or FrameworkContentElement))
			return;

		AddProperty(properties, addedPropertyNames, propertyName, () => DefaultStyleKeyHelper.GetDefaultStyleKey(dependencyObject));
	}

	private static void AddExtendedProperties(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		AddResourceKey(obj, propNames, properties, addedPropertyNames);
		AddToStringValue(obj, propNames, properties, addedPropertyNames);
		AddWinFormsCompatibilityProperties(obj, propNames, properties, addedPropertyNames);
		AddAutomationPeerProperties(obj, propNames, properties, addedPropertyNames);
		AddCollectionEntries(obj, propNames, properties, addedPropertyNames);
	}

	private static void AddWinFormsCompatibilityProperties(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		if (obj is not WinForms.Control control)
			return;

		AddProperty(properties, addedPropertyNames, propNames, "IsVisible", () => control.Visible);
		AddProperty(properties, addedPropertyNames, propNames, "IsEnabled", () => control.Enabled);
		AddProperty(properties, addedPropertyNames, propNames, "ActualWidth", () => control.Width);
		AddProperty(properties, addedPropertyNames, propNames, "ActualHeight", () => control.Height);
	}

	private static void AddResourceKey(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		const string propertyName = "x:Key";
		if (!propNames.Contains(propertyName))
			return;

		AddProperty(properties, addedPropertyNames, propertyName, () =>
		{
			var key = ResourceKeyCache.Instance.GetKey(obj);
			return ResourceKeyHelper.IsValidResourceKey(key) ? key : null;
		});
	}

	private static void AddToStringValue(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		const string propertyName = "ToString";
		if (!propNames.Contains(propertyName) || (obj is not string && !obj.GetType().IsValueType))
			return;

		AddProperty(properties, addedPropertyNames, propertyName, () => obj);
	}

	private static void AddAutomationPeerProperties(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		if (obj is not AutomationPeer automationPeer)
			return;

		AddProperty(properties, addedPropertyNames, propNames, "ClassName", automationPeer.GetClassName);
		AddProperty(properties, addedPropertyNames, propNames, "Name", automationPeer.GetName);
		AddProperty(properties, addedPropertyNames, propNames, "AcceleratorKey", automationPeer.GetAcceleratorKey);
		AddProperty(properties, addedPropertyNames, propNames, "AccessKey", automationPeer.GetAccessKey);
		AddProperty(properties, addedPropertyNames, propNames, "AutomationControlType", () => automationPeer.GetAutomationControlType());
		AddProperty(properties, addedPropertyNames, propNames, "AutomationId", automationPeer.GetAutomationId);
		AddProperty(properties, addedPropertyNames, propNames, "BoundingRectangle", () => automationPeer.GetBoundingRectangle());
		AddProperty(properties, addedPropertyNames, propNames, "ClickablePoint", () => automationPeer.GetClickablePoint());
		AddProperty(properties, addedPropertyNames, propNames, "HelpText", automationPeer.GetHelpText);
		AddProperty(properties, addedPropertyNames, propNames, "ItemStatus", automationPeer.GetItemStatus);
		AddProperty(properties, addedPropertyNames, propNames, "ItemType", automationPeer.GetItemType);
		AddProperty(properties, addedPropertyNames, propNames, "LabeledBy", automationPeer.GetLabeledBy);
		AddProperty(properties, addedPropertyNames, propNames, "LocalizedControlType", automationPeer.GetLocalizedControlType);
		AddProperty(properties, addedPropertyNames, propNames, "Orientation", () => automationPeer.GetOrientation());
		AddProperty(properties, addedPropertyNames, propNames, "SupportedPatterns", () =>
		{
			return string.Join(", ", Enum.GetValues(typeof(PatternInterface))
				.Cast<PatternInterface>()
				.Where(patternInterface => automationPeer.GetPattern(patternInterface) is not null)
				.Select(patternInterface => patternInterface.ToString()));
		});
	}

	private static void AddCollectionEntries(
		object obj,
		ISet<string> propNames,
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames)
	{
		if (!propNames.Any(x => x.StartsWith("this[", StringComparison.Ordinal)))
			return;

		if (obj is ResourceDictionary resourceDictionary)
		{
			foreach (var key in resourceDictionary.Keys)
			{
				var propertyName = $"this[{key}]";
				AddProperty(properties, addedPropertyNames, propNames, propertyName, () =>
				{
					resourceDictionary.TryGetValue(key, out var item, out var exception);
					return exception?.ToString() ?? item;
				});
			}

			return;
		}

		if (obj is ICollection collection)
		{
			var index = 0;
			foreach (var item in collection)
			{
				var propertyName = $"this[{index}]";
				AddProperty(properties, addedPropertyNames, propNames, propertyName, () => item);
				index++;
			}
		}
	}

	private static void AddProperty(
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames,
		ISet<string> propNames,
		string propertyName,
		Func<object?> readValue)
	{
		if (!propNames.Contains(propertyName))
			return;

		AddProperty(properties, addedPropertyNames, propertyName, readValue);
	}

	private static void AddProperty(
		ICollection<SnapshotProperty> properties,
		ISet<string> addedPropertyNames,
		string propertyName,
		Func<object?> readValue)
	{
		if (!addedPropertyNames.Add(propertyName))
			return;

		try
		{
			properties.Add(new SnapshotProperty(propertyName, readValue()));
		}
		catch (Exception e)
		{
			Log.Error($"Failed to read property '{propertyName}'.{Environment.NewLine}{e}");
		}
	}

	private static HashSet<PropertyDescriptor> GetAllProperties(object obj, Attribute[] attributes)
	{
		var propertiesToReturn = new HashSet<PropertyDescriptor>();
		object? currentObj = obj;

		var noException = false;
		while (!noException && currentObj is not null)
		{
			try
			{
				var properties = TypeDescriptor.GetProperties(currentObj, attributes);
				noException = true;

				MergeProperties(properties, propertiesToReturn);
			}
			catch (AmbiguousMatchException)
			{
				var type = currentObj.GetType();
				var properties = TypeDescriptor.GetProperties(type, attributes);

				MergeProperties(properties, propertiesToReturn);

				var nextBaseTypeWithDefaultConstructor = GetNextTypeWithDefaultConstructor(type);
				if (nextBaseTypeWithDefaultConstructor is null)
					break;

				currentObj = Activator.CreateInstance(nextBaseTypeWithDefaultConstructor);
			}
		}

		return propertiesToReturn;
	}

	private static bool HasDefaultConstructor(Type? type)
	{
		var constructors = type?.GetConstructors();
		if (constructors is null)
			return false;

		foreach (var constructor in constructors)
		{
			if (constructor.GetParameters().Length == 0)
				return true;
		}

		return false;
	}

	private static Type? GetNextTypeWithDefaultConstructor(Type type)
	{
		var currentType = type.BaseType;
		while (currentType is not null && !HasDefaultConstructor(currentType))
		{
			currentType = currentType.BaseType;
		}

		return currentType;
	}

	private static void MergeProperties(IEnumerable newProperties, HashSet<PropertyDescriptor> allProperties)
	{
		foreach (var newProperty in newProperties)
		{
			if (newProperty is PropertyDescriptor newPropertyDescriptor)
				allProperties.Add(newPropertyDescriptor);
		}
	}

	public readonly struct SnapshotProperty
	{
		public SnapshotProperty(string name, object? value)
		{
			Name = name;
			Value = value;
		}

		public string Name { get; }

		public object? Value { get; }
	}
}
