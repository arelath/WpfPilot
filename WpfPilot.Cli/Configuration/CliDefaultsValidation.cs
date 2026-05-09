namespace WpfPilot.Cli.Configuration;

using System;
using System.Collections.Generic;

public static class CliDefaultsValidation
{
	public static void Validate(CliDefaults defaults)
	{
		if (defaults is null)
			throw Invalid("Defaults document must be a JSON object.");

		if (defaults.SchemaVersion != 1)
			throw Invalid("schemaVersion must be 1.");

		if (defaults.Common is null)
			throw Invalid("common must be a JSON object.");

		if (defaults.Commands is null)
			throw Invalid("commands must be a JSON object.");

		ValidateCommon(defaults.Common);
		ValidateCommands(defaults.Commands);
	}

	private static void ValidateCommon(CliCommonDefaults common)
	{
		RequireOneOf(common.Format, "common.format", "json", "text");
		RequireOneOf(common.After, "common.after", "none", "target", "tree");
	}

	private static void ValidateCommands(CliCommandDefaults commands)
	{
		if (commands.Processes is null)
			throw Invalid("commands.processes must be a JSON object.");
		if (commands.Tree is null)
			throw Invalid("commands.tree must be a JSON object.");
		if (commands.Find is null)
			throw Invalid("commands.find must be a JSON object.");
		if (commands.Node is null)
			throw Invalid("commands.node must be a JSON object.");
		if (commands.Props is null)
			throw Invalid("commands.props must be a JSON object.");
		if (commands.Selectors is null)
			throw Invalid("commands.selectors must be a JSON object.");
		if (commands.Screenshot is null)
			throw Invalid("commands.screenshot must be a JSON object.");
		if (commands.Wait is null)
			throw Invalid("commands.wait must be a JSON object.");
		if (commands.Stream is null)
			throw Invalid("commands.stream must be a JSON object.");
		if (commands.Click is null)
			throw Invalid("commands.click must be a JSON object.");
		if (commands.Focus is null)
			throw Invalid("commands.focus must be a JSON object.");
		if (commands.Type is null)
			throw Invalid("commands.type must be a JSON object.");
		if (commands.Key is null)
			throw Invalid("commands.key must be a JSON object.");
		if (commands.Set is null)
			throw Invalid("commands.set must be a JSON object.");
		if (commands.Raise is null)
			throw Invalid("commands.raise must be a JSON object.");
		if (commands.Invoke is null)
			throw Invalid("commands.invoke must be a JSON object.");
		if (commands.Pipe is null)
			throw Invalid("commands.pipe must be a JSON object.");

		RequireOneOf(commands.Tree.Shape, "commands.tree.shape", "flat", "nested");
		RequireStringList(commands.Tree.Props, "commands.tree.props");
		RequireNullableStringList(commands.Tree.TypeNames, "commands.tree.typeNames");
		RequireStringList(commands.Find.Include, "commands.find.include");
		RequireStringList(commands.Props.Props, "commands.props.props");
		RequireImageFormat(commands.Screenshot.ImageFormat, "commands.screenshot.imageFormat");
		RequireStringList(commands.Stream.Props, "commands.stream.props");
		RequireImageFormat(commands.Stream.ImageFormat, "commands.stream.imageFormat");
		RequireOneOf(commands.Click.Button, "commands.click.button", "left", "right", "Left", "Right");

		ValidateSelector(commands.Click.Selector, "commands.click.selector");
		ValidateSelector(commands.Focus.Selector, "commands.focus.selector");
		ValidateSelector(commands.Type.Selector, "commands.type.selector");
		ValidateSelector(commands.Set.Selector, "commands.set.selector");
		ValidateSelector(commands.Raise.Selector, "commands.raise.selector");
		ValidateSelector(commands.Invoke.Selector, "commands.invoke.selector");

		if (commands.Pipe.Status is null)
			throw Invalid("commands.pipe.status must be a JSON object.");
	}

	private static void ValidateSelector(CliElementSelectorDefaults selector, string path)
	{
		if (selector is null)
			throw Invalid($"{path} must be a JSON object.");
	}

	private static void ValidateSelector(CliElementSelectorWithoutTextDefaults selector, string path)
	{
		if (selector is null)
			throw Invalid($"{path} must be a JSON object.");
	}

	private static void RequireImageFormat(string value, string path)
	{
		RequireOneOf(value, path, "png", "jpg", "jpeg", "bmp", "gif");
	}

	private static void RequireOneOf(string value, string path, params string[] allowedValues)
	{
		if (value is null)
			throw Invalid($"{path} is required.");

		foreach (var allowedValue in allowedValues)
		{
			if (string.Equals(value, allowedValue, StringComparison.Ordinal))
				return;
		}

		throw Invalid($"{path} must be one of: {string.Join(", ", allowedValues)}.");
	}

	private static void RequireStringList(IReadOnlyList<string> values, string path)
	{
		if (values is null)
			throw Invalid($"{path} must be an array.");

		for (var index = 0; index < values.Count; index++)
		{
			if (string.IsNullOrWhiteSpace(values[index]))
				throw Invalid($"{path}[{index}] must be a non-empty string.");
		}
	}

	private static void RequireNullableStringList(IReadOnlyList<string>? values, string path)
	{
		if (values is not null)
			RequireStringList(values, path);
	}

	private static CliDefaultsException Invalid(string message)
	{
		return new CliDefaultsException(message);
	}
}
