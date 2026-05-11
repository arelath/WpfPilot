namespace WpfPilot.Interop;

using System.Linq.Expressions;

internal sealed class Eval
{
	public Eval(string expressionJson)
	{
		ExpressionJson = expressionJson;
	}

	private Eval(LambdaExpression expression)
	{
		ExpressionJson = ExpressionPayloadSerializer.Instance.Serialize(expression);
	}

	public static Eval SerializeCode(LambdaExpression expression) =>
		new(expression);

	public string Type { get; } = EvalType;
	public string ExpressionJson { get; }
	public const string EvalType = "p:Eval";
}
