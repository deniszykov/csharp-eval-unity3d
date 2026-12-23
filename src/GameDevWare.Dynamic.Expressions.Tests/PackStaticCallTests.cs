using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class PackStaticCallTests
{
	public static class StaticClass
	{
		public static string NoArguments() { return "none"; }
		public static string Overloaded(int value) { return "int"; }
		public static string Overloaded(string value) { return "string"; }
		public static string Overloaded(object value) { return "object"; }
		public static int Sum(int first, params int[] others) { return first + others.Sum(); }
		public static T Generic<T>(T value) { return value; }
		public static string TypeName<T>() { return typeof(T).Name; }
	}

	public class InstanceClass
	{
		public string Overloaded(sbyte value) { return "sbyte"; }
		public string Overloaded(int value) { return "int"; }
		public T Generic<T>(T value) { return value; }
	}

	private static readonly ITypeResolver TypeResolver = new KnownTypeResolver(typeof(StaticClass), typeof(InstanceClass), typeof(Math), typeof(Enumerable), typeof(List<int>));

	public static IEnumerable<object[]> StaticCallData()
	{
		var expressions = new Expression<Func<object>>[] {
			() => Math.Max(1, 2),
			() => Math.Max(1.5, 2.5),
			() => StaticClass.NoArguments(),
			() => StaticClass.Overloaded(1),
			() => StaticClass.Overloaded("a"),
			() => StaticClass.Overloaded((object)1),
			() => StaticClass.Overloaded((object)"a"),
			() => StaticClass.Sum(1),
			() => StaticClass.Sum(1, 2, 3),
			() => StaticClass.Generic(1),
			() => StaticClass.Generic<object>("a"),
			() => StaticClass.TypeName<string>(),
			() => Math.Max(Math.Abs(-5), 2).ToString(),
			() => string.Concat("a", "b"),
			() => new List<int> { 1, 2 }.Count(),
			// instance methods are bound by same rules
			() => new InstanceClass().Overloaded(1),
			() => new InstanceClass().Generic("a"),
		};
		return expressions.Select(e => new object[] { e.Body.ToString(), e });
	}

	[Theory]
	[MemberData(nameof(StaticCallData))]
	public void PackUnpackTest(string name, Expression<Func<object>> expression)
	{
		Assert.NotNull(name);

		var expected = expression.Compile().Invoke();
		var packed = ExpressionPacker.Pack(expression);
		var actual = ExpressionPacker.UnpackLambda<Func<object>>(packed, TypeResolver);

		Assert.Equal(expected, actual.Compile().Invoke());
		Assert.Equal(expected, actual.CompileAot(true).Invoke());
	}

	[Fact]
	public void PackParsedExpressionTest()
	{
		var packed = ExpressionPacker.Pack(CSharpExpression.ParseFunc<int>("Math.Max(1, 2)"));

		Assert.Equal(2, ExpressionPacker.UnpackLambda<Func<int>>(packed).Compile().Invoke());
	}

	[Fact]
	public void MissingTargetOfInstanceMethodTest()
	{
		Expression<Func<object>> expression = () => new InstanceClass().Generic("a");
		var packed = ExpressionPacker.Pack(expression);
		var call = Find(packed, "Call");
		call.Remove("expression");

		Assert.Throws<ExpressionParserException>(() => ExpressionPacker.UnpackLambda<Func<object>>(packed, TypeResolver));
	}

	private static Dictionary<string, object> Find(Dictionary<string, object> node, string expressionType)
	{
		if (node.TryGetValue("expressionType", out var type) && Equals(type, expressionType))
			return node;

		return node.Values.OfType<Dictionary<string, object>>().Select(child => Find(child, expressionType)).FirstOrDefault(found => found != null);
	}
}
