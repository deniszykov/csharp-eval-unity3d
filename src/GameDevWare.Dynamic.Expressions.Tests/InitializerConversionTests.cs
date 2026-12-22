using System;
using System.Collections.Generic;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class InitializerConversionTests
{
	private static readonly KnownTypeResolver InitTypesResolver = new(typeof(InitClass), typeof(InitStruct), typeof(List<double>), typeof(List<object>),
		typeof(List<string>), typeof(List<int?>), typeof(List<decimal?>), typeof(List<IEnumerable<object>>), typeof(Dictionary<string, object>),
		typeof(Dictionary<string, double>));

	[Theory]
	[InlineData("new InitClass { DoubleField = 2 }.DoubleField", 2.0)]
	[InlineData("new InitClass { DoubleProperty = 2 }.DoubleProperty", 2.0)]
	[InlineData("new InitClass { ByteField = 255 }.ByteField", (byte)255)]
	[InlineData("new InitClass { LongField = 2 }.LongField", 2L)]
	[InlineData("new InitClass { LongProperty = -2 }.LongProperty", -2L)]
	[InlineData("new InitClass { FloatField = 2 }.FloatField", 2.0f)]
	[InlineData("new InitClass { Inner = { DoubleField = 2 } }.Inner.DoubleField", 2.0)]
	[InlineData("new InitStruct(1) { DoubleField = 2 }.DoubleField", 2.0)]
	[InlineData("new InitStruct(1) { DoubleProperty = 2 }.DoubleProperty", 2.0)]
	[InlineData("new InitStruct(1) { ByteField = 255 }.ByteField", (byte)255)]
	[InlineData("new InitStruct(1) { LongField = 2 }.LongField", 2L)]
	[InlineData("new InitStruct(1) { FloatField = 2 }.FloatField", 2.0f)]
	public void MemberInitConvertsConstantTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected, expected.GetType());
	}

	[Theory]
	[InlineData("new InitClass { DoubleField = arg1 }.DoubleField", 70000.0)]
	[InlineData("new InitClass { LongProperty = arg1 }.LongProperty", 70000L)]
	[InlineData("new InitClass { FloatField = arg1 }.FloatField", 70000.0f)]
	[InlineData("new InitStruct(1) { DoubleProperty = arg1 }.DoubleProperty", 70000.0)]
	[InlineData("new InitStruct(1) { LongField = arg1 + 1 }.LongField", 70001L)]
	public void MemberInitConvertsParameterTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected, expected.GetType(), 70000);
	}

	// Without a conversion these produce invalid IL: the process crashes or the member gets garbage.
	[Theory]
	[InlineData("new InitClass { ObjectField = 70000 }.ObjectField", 70000, typeof(object))]
	[InlineData("new InitClass { ObjectProperty = arg1 }.ObjectProperty", 70000, typeof(object))]
	[InlineData("new InitClass { NullableField = 2 }.NullableField", 2, typeof(int?))]
	[InlineData("new InitClass { NullableProperty = arg1 }.NullableProperty", 70000, typeof(int?))]
	[InlineData("new InitClass { NullableField = null }.NullableField", null, typeof(int?))]
	[InlineData("new InitClass { ObjectField = null }.ObjectField", null, typeof(object))]
	[InlineData("new InitStruct(1) { ObjectField = 70000 }.ObjectField", 70000, typeof(object))]
	[InlineData("new InitStruct(1) { ObjectProperty = arg1 }.ObjectProperty", 70000, typeof(object))]
	[InlineData("new InitStruct(1) { NullableField = 2 }.NullableField", 2, typeof(int?))]
	[InlineData("new InitStruct(1) { NullableProperty = arg1 }.NullableProperty", 70000, typeof(int?))]
	public void MemberInitBoxesAndWrapsValueTest(string expression, object expected, Type resultType)
	{
		AssertEvaluates(expression, expected, resultType, 70000);
	}

	// Int32 to Decimal is a user-defined operator, its result still has to be wrapped into Decimal?.
	[Fact]
	public void MemberInitWrapsResultOfImplicitOperatorTest()
	{
		AssertEvaluates("new InitClass { NullableDecimalField = arg1 }.NullableDecimalField", 70000m, typeof(decimal?), 70000);
	}

	[Fact]
	public void InitializersKeepReferenceConversionsTest()
	{
		AssertEvaluates("new InitClass { ObjectField = \"a\" }.ObjectField", "a", typeof(object));
		AssertEvaluates("new InitClass { EnumerableField = new List<string> { \"a\" } }.EnumerableField", new[] { "a" }, typeof(IEnumerable<object>));
		AssertEvaluates("new List<IEnumerable<object>> { new List<string> { \"a\" } }", new List<IEnumerable<object>> { new[] { "a" } },
			typeof(List<IEnumerable<object>>));
		AssertEvaluates("new object[] { \"a\", null }", new object[] { "a", null }, typeof(object[]));
	}

	[Fact]
	public void NewArrayInitConvertsElementsTest()
	{
		AssertEvaluates("new double[] { 1, 2.5, arg1 }", new[] { 1, 2.5, 70000 }, typeof(double[]), 70000);
		AssertEvaluates("new byte[] { 1, 255 }", new byte[] { 1, 255 }, typeof(byte[]));
		AssertEvaluates("new long[] { 1, arg1 }", new long[] { 1, 70000 }, typeof(long[]), 70000);
		AssertEvaluates("new float[] { 1, arg1 }", new float[] { 1, 70000 }, typeof(float[]), 70000);
		AssertEvaluates("new object[] { 1, \"a\", arg1 }", new object[] { 1, "a", 70000 }, typeof(object[]), 70000);
		AssertEvaluates("new Nullable<int>[] { 1, null, arg1 }", new int?[] { 1, null, 70000 }, typeof(int?[]), 70000);
		AssertEvaluates("new Nullable<decimal>[] { arg1 }", new decimal?[] { 70000 }, typeof(decimal?[]), 70000);
	}

	[Fact]
	public void ListInitConvertsElementsTest()
	{
		AssertEvaluates("new List<double> { 1, 2.5, arg1 }", new List<double> { 1, 2.5, 70000 }, typeof(List<double>), 70000);
		AssertEvaluates("new List<object> { 1, \"a\", arg1 }", new List<object> { 1, "a", 70000 }, typeof(List<object>), 70000);
		AssertEvaluates("new List<int?> { 1, null, arg1 }", new List<int?> { 1, null, 70000 }, typeof(List<int?>), 70000);
		AssertEvaluates("new List<decimal?> { arg1 }", new List<decimal?> { 70000 }, typeof(List<decimal?>), 70000);
		AssertEvaluates("new Dictionary<string, object> { { \"a\", 1 } }", new Dictionary<string, object> { { "a", 1 } }, typeof(Dictionary<string, object>));
		AssertEvaluates("new Dictionary<string, double> { { \"a\", arg1 } }", new Dictionary<string, double> { { "a", 70000 } },
			typeof(Dictionary<string, double>), 70000);
		AssertEvaluates("new InitClass { DoubleList = { 1, arg1 } }.DoubleList", new List<double> { 1, 70000 }, typeof(List<double>), 70000);
	}

	[Theory]
	[InlineData("new InitClass { ByteField = 300 }")]
	[InlineData("new InitClass { IntField = 2.5 }")]
	[InlineData("new InitClass { IntField = arg1 }")]
	[InlineData("new InitClass { IntField = \"a\" }")]
	[InlineData("new InitClass { IntField = null }")]
	[InlineData("new InitClass { FloatField = 1e39 }")]
	[InlineData("new InitClass { NullableField = \"a\" }")]
	[InlineData("new InitClass { DoubleList = { \"a\" } }")]
	[InlineData("new InitStruct(1) { ByteField = 300 }")]
	[InlineData("new InitStruct(1) { NullableField = arg1 }")]
	[InlineData("new byte[] { 300 }")]
	[InlineData("new int[] { 1, arg1 }")]
	[InlineData("new int[] { null }")]
	[InlineData("new string[] { 1 }")]
	[InlineData("new List<double> { \"a\" }")]
	[InlineData("new List<int?> { arg1 }")]
	[InlineData("new List<string> { 1 }")]
	public void InitializerRejectsIncompatibleValueTest(string expression)
	{
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<double, object>(expression, "arg1", InitTypesResolver));
	}

	[Theory]
	[InlineData("new int[] { 1, \"abc\" }", 16)]
	[InlineData("new List<double> { 1, \"abc\" }", 23)]
	public void InitializerErrorPointsToIncompatibleValueTest(string expression, int expectedColumn)
	{
		var error = Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>(expression, InitTypesResolver));

		Assert.Equal(1, error.LineNumber);
		Assert.Equal(expectedColumn, error.ColumnNumber);
		Assert.Contains("String", error.Message);
	}

	private static void AssertEvaluates(string expression, object expected, Type resultType, int argument = 0)
	{
		var types = new[] { typeof(int), resultType };
		var lambda = ExpressionUtils.ParseFunc(expression, types, InitTypesResolver);

		var actual = ExpressionUtils.Evaluate(expression, types, true, InitTypesResolver, argument);
		var actualAlt = lambda.Compile().DynamicInvoke(argument);

		Assert.Equal(expected, actual);
		Assert.Equal(expected, actualAlt);
	}
}

public class InitClass
{
	public byte ByteField;
	public double DoubleField;
	public List<double> DoubleList = new();
	public IEnumerable<object> EnumerableField;
	public float FloatField;
	public InitInner Inner = new();
	public int IntField;
	public long LongField;
	public decimal? NullableDecimalField;
	public int? NullableField;
	public object ObjectField;
	public double DoubleProperty { get; set; }
	public long LongProperty { get; set; }
	public int? NullableProperty { get; set; }
	public object ObjectProperty { get; set; }
}

public class InitInner
{
	public double DoubleField;
}

public struct InitStruct
{
	public byte ByteField;
	public double DoubleField;
	public float FloatField;
	public int IntField;
	public long LongField;
	public int? NullableField;
	public object ObjectField;
	public double DoubleProperty { get; set; }
	public int? NullableProperty { get; set; }
	public object ObjectProperty { get; set; }

	public InitStruct(int value) : this()
	{
		this.IntField = value;
	}
}
