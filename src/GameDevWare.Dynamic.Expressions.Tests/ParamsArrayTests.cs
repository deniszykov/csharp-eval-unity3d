using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class ParamsArrayTests
{
	private static readonly KnownTypeResolver ParamsTypesResolver = new(typeof(ParamsClass), typeof(ParamsExtensions), typeof(ParamsPicks),
		typeof(List<int>), typeof(object[]), typeof(int[]));

	[Theory]
	[InlineData("ParamsClass.Sum()", 0.0)]
	[InlineData("ParamsClass.Sum(1)", 1.0)]
	[InlineData("ParamsClass.Sum(1, 2.5, 3)", 6.5)]
	[InlineData("ParamsClass.Sum(arg1, 1)", 70001.0)]
	[InlineData("ParamsClass.Sum(new double[] { 1, 2 })", 3.0)]
	[InlineData("ParamsClass.Sum(ParamsClass.Sum(1, 2), ParamsClass.Sum(), 4)", 7.0)]
	[InlineData("ParamsClass.Join(\"-\")", "-:")]
	[InlineData("ParamsClass.Join(\"-\", 1)", "-:1")]
	[InlineData("ParamsClass.Join(\"-\", 1, \"x\", null, arg1)", "-:1,x,,70000")]
	[InlineData("ParamsClass.Join(\"-\", new object[] { 1, 2 })", "-:1,2")]
	[InlineData("ParamsClass.Join(\"-\", new int[] { 1, 2 })", "-:System.Int32[]")]
	[InlineData("ParamsClass.Join(\"-\", null)", "-:null")]
	[InlineData("ParamsClass.Join(prefix: \"-\")", "-:")]
	[InlineData("ParamsClass.Join(prefix: \"-\", values: new object[] { 1 })", "-:1")]
	[InlineData("ParamsClass.CountNullable(1, null, arg1)", 3)]
	[InlineData("ParamsClass.CountDecimals(1, null, arg1)", 3)]
	[InlineData("ParamsClass.Call(1, x => x + 1, x => x * 10)", 20)]
	[InlineData("ParamsClass.Call(1, x => x + 1)", 2)]
	[InlineData("new ParamsClass().Total", 0)]
	[InlineData("new ParamsClass(1, 2, 3).Total", 6)]
	[InlineData("new ParamsClass(1, 2)[3, 4]", 10)]
	[InlineData("new ParamsClass(1, 2)[3]", 6)]
	[InlineData("new ParamsClass(1).Add(2, 3)", 6)]
	[InlineData("new ParamsClass(1).AddExtension()", 1)]
	[InlineData("new ParamsClass(1).AddExtension(2, 3)", 6)]
	[InlineData("ParamsClass.SumDelegate(1, 2, 3)", 6)]
	[InlineData("ParamsClass.SumDelegate()", 0)]
	[InlineData("String.Format(\"{0}{1}{2}{3}\", 1, \"a\", 3, arg1)", "1a370000")]
	[InlineData("String.Concat(\"a\", \"b\", \"c\", \"d\", \"e\", \"f\")", "abcdef")]
	[InlineData("String.Concat(\"a\", \"b\", \"c\", \"d\", \"e\")", "abcde")]
	public void ParamsCallTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected);
	}

	[Theory]
	[InlineData("ParamsClass.TypeOf(1, 2, 3)", "Int32:3")]
	[InlineData("ParamsClass.TypeOf(1)", "Int32:1")]
	[InlineData("ParamsClass.TypeOf(\"a\", \"b\")", "String:2")]
	[InlineData("ParamsClass.TypeOf(new int[] { 1, 2 })", "Int32:2")]
	[InlineData("ParamsClass.TypeOf(new int[] { 1 }, new int[] { 2 })", "Int32[]:2")]
	[InlineData("ParamsClass.TypeOf(2.5, 1)", "Double:2")]
	[InlineData("ParamsClass.TypeOf<object>(1, \"a\")", "Object:2")]
	[InlineData("ParamsClass.TypeOf<int>()", "Int32:0")]
	[InlineData("ParamsClass.Project(3, x => x + 1.5, x => x * 2.5)", "Double:2")]
	public void GenericParamsCallTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected);
	}

	[Theory]
	[InlineData("ParamsClass.Sum(\"a\")")]
	[InlineData("ParamsClass.Sum(1, \"a\")")]
	[InlineData("ParamsClass.CountInts(1, 2.5)")]
	[InlineData("ParamsClass.CountInts(1, null)")]
	[InlineData("ParamsClass.Join()")]
	[InlineData("ParamsClass.Join(\"-\", 1, values: new object[] { 1 })")]
	[InlineData("ParamsClass.TypeOf()")]
	[InlineData("ParamsClass.TypeOf(1, \"a\")")]
	[InlineData("ParamsClass.NotParams(1, 2)")]
	public void ParamsCallRejectsWrongArgumentsTest(string expression)
	{
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>(expression, ParamsTypesResolver));
	}

	// expected value is produced by the same call bound by C# compiler
	public static IEnumerable<object[]> OverloadPicks()
	{
		yield return new object[] { "ParamsPicks.A(1, 2)", ParamsPicks.A(1, 2) };
		yield return new object[] { "ParamsPicks.A(\"a\", 2)", ParamsPicks.A("a", 2) };
		yield return new object[] { "ParamsPicks.A(1, 2, 3)", ParamsPicks.A(1, 2, 3) };
		yield return new object[] { "ParamsPicks.B(1)", ParamsPicks.B(1) };
		yield return new object[] { "ParamsPicks.B()", ParamsPicks.B() };
		yield return new object[] { "ParamsPicks.B(1, 2)", ParamsPicks.B(1, 2) };
		yield return new object[] { "ParamsPicks.B(1, 2, 3)", ParamsPicks.B(1, 2, 3) };
		yield return new object[] { "ParamsPicks.C(\"a\", 1)", ParamsPicks.C("a", 1) };
		yield return new object[] { "ParamsPicks.C(\"a\", 1, 2)", ParamsPicks.C("a", 1, 2) };
		yield return new object[] { "ParamsPicks.C(\"a\", 1, 2, 3)", ParamsPicks.C("a", 1, 2, 3) };
		yield return new object[] { "ParamsPicks.C(\"a\")", ParamsPicks.C("a") };
		yield return new object[] { "ParamsPicks.D(1, 2)", ParamsPicks.D(1, 2) };
		yield return new object[] { "ParamsPicks.D(1, \"a\")", ParamsPicks.D(1, "a") };
		yield return new object[] { "ParamsPicks.E(\"a\", \"b\")", ParamsPicks.E("a", "b") };
		yield return new object[] { "ParamsPicks.E(\"a\", \"b\", \"c\")", ParamsPicks.E("a", "b", "c") };
		yield return new object[] { "ParamsPicks.E(1, 2, 3)", ParamsPicks.E(1, 2, 3) };
	}

	[Theory, MemberData(nameof(OverloadPicks))]
	public void ParamsOverloadMatchesCompilerTest(string expression, string expected)
	{
		AssertEvaluates(expression, expected);
	}

	[Fact]
	public void DeclaredMethodWinsOverParamsExtensionTest()
	{
		AssertEvaluates("new ParamsClass(1).Declared(1, 2)", "declared");
	}

	private static void AssertEvaluates(string expression, object expected)
	{
		var lambda = CSharpExpression.ParseFunc<int, object>(expression, "arg1", ParamsTypesResolver);

		Assert.Equal(expected, lambda.CompileAot(true)(70000));
		Assert.Equal(expected, lambda.Compile()(70000));
	}
}

public delegate int ParamsDelegate(params int[] values);

public class ParamsClass
{
	public static readonly ParamsDelegate SumDelegate = values => new ParamsClass(values).Total;

	public readonly int Total;

	public ParamsClass(params int[] values)
	{
		foreach (var value in values) this.Total += value;
	}

	public int this[params int[] values] => this.Add(values);

	public int Add(params int[] values) => this.Total + new ParamsClass(values).Total;
	public string Declared(params int[] values) => "declared";

	public static double Sum(params double[] values)
	{
		var sum = 0.0;
		foreach (var value in values) sum += value;
		return sum;
	}
	public static string Join(string prefix, params object[] values) => prefix + ":" + (values == null ? "null" : string.Join(",", values));
	public static int CountInts(params int[] values) => values.Length;
	public static int CountNullable(params int?[] values) => values.Length;
	public static int CountDecimals(params decimal?[] values) => values.Length;
	public static int NotParams(int[] values) => values.Length;
	public static int Call(int value, params Func<int, int>[] functions)
	{
		foreach (var function in functions) value = function(value);
		return value;
	}
	public static string TypeOf<T>(params T[] values) => typeof(T).Name + ":" + values.Length;
	public static string Project<T, TResult>(T value, params Func<T, TResult>[] functions) => typeof(TResult).Name + ":" + functions.Length;
}

public static class ParamsExtensions
{
	public static int AddExtension(this ParamsClass target, params int[] values) => target.Add(values);
	public static string Declared(this ParamsClass target, int a, int b) => "extension";
}

public static class ParamsPicks
{
	public static string A(object a, object b) => "A(object, object)";
	public static string A(params int[] a) => "A(params int[])";

	public static string B() => "B()";
	public static string B(int a) => "B(int)";
	public static string B(int a, params int[] b) => "B(int, params int[])";
	public static string B(params int[] a) => "B(params int[])";

	public static string C(string a, object b) => "C(string, object)";
	public static string C(string a, object b, object c) => "C(string, object, object)";
	public static string C(string a, params object[] b) => "C(string, params object[])";

	public static string D(params int[] a) => "D(params int[])";
	public static string D(params double[] a) => "D(params double[])";
	public static string D(params object[] a) => "D(params object[])";

	public static string E(object a, object b, object c) => "E(object, object, object)";
	public static string E(params object[] a) => "E(params object[])";
	public static string E(params string[] a) => "E(params string[])";
}
