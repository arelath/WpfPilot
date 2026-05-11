namespace WpfPilot.Interop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Serialize.Linq.Factories;
using Serialize.Linq.Interfaces;
using Serialize.Linq.Serializers;

internal interface IExpressionPayloadSerializer
{
	string Serialize(LambdaExpression expression);
	LambdaExpression Deserialize(string expressionJson);
}

internal sealed class ExpressionPayloadSerializer : IExpressionPayloadSerializer
{
	public static IExpressionPayloadSerializer Instance { get; } = new ExpressionPayloadSerializer();

	private ExpressionPayloadSerializer()
	{
	}

	public string Serialize(LambdaExpression expression)
	{
		if (!ExpressionPayloadOptions.AllowUnsafeSyncOverAsync)
			SyncOverAsyncGuard.ThrowIfUnsafe(expression);

		var serializableExpression = (LambdaExpression) new EnumConstantRewriter().Visit(expression)!;
		return Serializer.SerializeText(serializableExpression);
	}

	public LambdaExpression Deserialize(string expressionJson) =>
		(LambdaExpression) Serializer.DeserializeText(expressionJson);

	private static readonly FactorySettings Settings = new()
	{
		AllowPrivateFieldAccess = true,
	};

	private static readonly ExpressionSerializer Serializer = new WpfPilotSerializeLinqSerializer();

	private sealed class SyncOverAsyncGuard : ExpressionVisitor
	{
		public static void ThrowIfUnsafe(Expression expression)
		{
			new SyncOverAsyncGuard().Visit(expression);
		}

		protected override Expression VisitMember(MemberExpression node)
		{
			if (node.Member.Name == "Result" && IsTaskType(node.Expression?.Type))
			{
				throw new InvalidOperationException(@"Task.Result will cause a deadlock.
Use the async version of the given method.
EG Invoke(() => FooAsync().Result) -> InvokeAsync(() => FooAsync())");
			}

			return base.VisitMember(node);
		}

		protected override Expression VisitMethodCall(MethodCallExpression node)
		{
			if (node.Method.Name == "GetAwaiter" && IsTaskType(node.Method.DeclaringType))
			{
				throw new InvalidOperationException(@"GetAwaiter() will cause a deadlock.
Use the async version of the given method.
EG Invoke(() => FooAsync().GetAwaiter().GetResult()) -> InvokeAsync(() => FooAsync())");
			}

			if (node.Method.Name == "Wait" && IsTaskType(node.Method.DeclaringType))
			{
				throw new InvalidOperationException(@"Wait() will cause a deadlock.
Use the async version of the given method.
EG Invoke(() => FooAsync().Wait()) -> InvokeAsync(() => FooAsync())");
			}

			return base.VisitMethodCall(node);
		}

		private static bool IsTaskType(Type? type) =>
			type is not null && typeof(Task).IsAssignableFrom(type);
	}

	private sealed class EnumConstantRewriter : ExpressionVisitor
	{
		protected override Expression VisitConstant(ConstantExpression node)
		{
			if (node.Value is null || !node.Type.IsEnum)
				return base.VisitConstant(node);

			var underlyingType = Enum.GetUnderlyingType(node.Type);
			var underlyingValue = Convert.ChangeType(node.Value, underlyingType, CultureInfo.InvariantCulture);
			return Expression.Convert(Expression.Constant(underlyingValue, underlyingType), node.Type);
		}
	}

	private sealed class WpfPilotSerializeLinqSerializer : ExpressionSerializer
	{
		public WpfPilotSerializeLinqSerializer()
			: base(new JsonSerializer(), Settings)
		{
		}

		protected override INodeFactory CreateFactory(Expression expression, FactorySettings factorySettings)
		{
			var expectedTypes = ExpressionExpectedTypeCollector.Collect(expression);
			if (expression is LambdaExpression lambda)
				expectedTypes.AddRange(lambda.Parameters.Select(p => p.Type));

			return new DefaultNodeFactory(expectedTypes, factorySettings);
		}
	}

	private sealed class ExpressionExpectedTypeCollector : ExpressionVisitor
	{
		private readonly HashSet<Type> ExpectedTypes = new();

		public static List<Type> Collect(Expression expression)
		{
			var collector = new ExpressionExpectedTypeCollector();
			collector.Visit(expression);
			return collector.ExpectedTypes.ToList();
		}

		protected override Expression VisitMember(MemberExpression node)
		{
			AddExpectedType(node.Member.DeclaringType);
			return base.VisitMember(node);
		}

		protected override Expression VisitConstant(ConstantExpression node)
		{
			AddExpectedType(node.Value?.GetType());
			return base.VisitConstant(node);
		}

		private void AddExpectedType(Type? type)
		{
			if (type == null || IsCompilerGeneratedClosure(type))
				return;

			ExpectedTypes.Add(type);
		}

		private static bool IsCompilerGeneratedClosure(Type type) =>
			type.Name.IndexOf("<>c__", StringComparison.Ordinal) >= 0;
	}
}
