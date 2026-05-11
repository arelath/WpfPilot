namespace WpfPilot.AppDriverPayload.Commands;

using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;
using WpfPilot.Utility.WpfUtility.SelectionHighlight;
using WpfPilot.Utility.WpfUtility.Tree;
using static WpfPilot.Interop.NamedPipeServer;

internal static class InvokeCommand
{
	public static async Task ProcessAsync(Command command, TreeItem appRoot)
	{
		var request = CommandValueReader.Read<InvokeCommandRequest>(command.Value);
		var targetIdString = request.TargetId;
		if (!Guid.TryParse(targetIdString, out Guid targetId))
			throw new ArgumentException($"Invalid TargetId `{targetIdString}`");

		var target = TreeItem.GetTarget(appRoot, targetId);
		if (target is null)
		{
			command.Respond(StandardIpcResponse.StaleElement());
			return;
		}

		var code = request.Code ?? throw new ArgumentNullException("Missing Code property.");

		if (target is DependencyObject dp)
			UIHighlight.Select(dp);

		var func = ArgsMapper.MapSingle(code) as Delegate ??
			throw new ArgumentException($"Cannot convert type '{code.GetType()}' to '{typeof(Delegate)}'.");

		object? result = null;
		if (func.Method.ReturnType.IsSubclassOf(typeof(Task)))
		{
			dynamic task = func.DynamicInvoke(target) ?? throw new InvalidOperationException("Invoke expression returned null instead of a Task.");
			result = await task;
		}
		else if (func.Method.ReturnType == typeof(Task))
		{
			dynamic task = func.DynamicInvoke(target) ?? throw new InvalidOperationException("Invoke expression returned null instead of a Task.");
			await task;
		}
		else
		{
			result = func.DynamicInvoke(target);
		}

		command.Respond(ArgsMapper.IsSerializable(result) ? WrappedArg<object>.Wrap(result) : StandardIpcResponse.UnserializableResult());
	}

	public const BindingFlags InvokeCommandBindings = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
}
