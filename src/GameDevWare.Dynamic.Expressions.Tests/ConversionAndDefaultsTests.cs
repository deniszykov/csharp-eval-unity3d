using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class ConversionAndDefaultsTests
{
	private static readonly KnownTypeResolver TypesResolver = new(typeof(DefaultsClass), typeof(DayOfWeek), typeof(List<int?[]>));

	[Theory]
	[InlineData("DefaultsClass.TakeByte(DefaultsClass.UInt())")]
	[InlineData("DefaultsClass.TakeByte(DefaultsClass.ULong())")]
	[InlineData("DefaultsClass.TakeInt(DefaultsClass.UInt())")]
	[InlineData("DefaultsClass.TakeLong(DefaultsClass.ULong())")]
	[InlineData("DefaultsClass.TakeShort(DefaultsClass.UShort())")]
	[InlineData("DefaultsClass.TakeByte(3000000000)")]
	[InlineData("DefaultsClass.TakeInt(3000000000)")]
	[InlineData("DefaultsClass.TakeBytes(1, DefaultsClass.UInt())")]
	[InlineData("new DefaultsClass { ByteField = DefaultsClass.UInt() }")]
	[InlineData("new DefaultsClass { ByteField = 3000000000 }")]
	[InlineData("new byte[] { DefaultsClass.UInt() }")]
	[InlineData("new int[] { DefaultsClass.UInt() }")]
	[InlineData("1?[]")]
	[InlineData("DefaultsClass.UInt()?[]")]
	[InlineData("new DefaultsClass().Numbers?[]")]
	[InlineData("new ?[1]")]
	[InlineData("new int[]?[1]")]
	[InlineData("new DefaultsClass { PrivateSetter = 1 }")]
	[InlineData("new DefaultsClass { WithoutSetter = 1 }")]
	[InlineData("new DefaultsClass { ReadOnlyField = 1 }")]
	public void RejectedTest(string expression)
	{
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>(expression, TypesResolver));
	}

	[Theory]
	[InlineData("DefaultsClass.TakeByte(200u)", (byte)200)]
	[InlineData("DefaultsClass.TakeLong(DefaultsClass.UInt())", 300L)]
	[InlineData("DefaultsClass.TakeInt(DefaultsClass.UShort())", 300)]
	[InlineData("DefaultsClass.TakeByte(unchecked((byte)DefaultsClass.UInt()))", (byte)44)]
	[InlineData("DefaultsClass.TakeNullableDecimal(DefaultsClass.TakeInt(5))", "5")]
	[InlineData("DefaultsClass.TakeNullableDecimal(5)", "5")]
	[InlineData("DefaultsClass.TakeNullableDecimal(null)", "null")]
	[InlineData("DefaultsClass.UInt() + 1", 301L)]
	[InlineData("DefaultsClass.ULong() + 1", 301UL)]
	[InlineData("new int?[] { 1, null }.Length", 2)]
	[InlineData("new int?[] { 1, null }[0]", 1)]
	[InlineData("new int?[2].Length", 2)]
	[InlineData("new System.DayOfWeek?[3].Length", 3)]
	[InlineData("typeof(int?[])", typeof(int?[]))]
	[InlineData("((int?[])new int?[] { 1 }).Length", 1)]
	[InlineData("new List<int?[]> { new int?[] { 1 } }.Count", 1)]
	[InlineData("new DefaultsClass().Numbers?[1]", 2)]
	[InlineData("DefaultsClass.TakeInt(1) > 0 ? 1 : 2", 1)]
	[InlineData("1.Equals(1)", true)]
	[InlineData("1.ToString()", "1")]
	[InlineData("1.5.Equals(1.5)", true)]
	[InlineData("1e+3", 1000.0)]
	[InlineData("1e39", 1e39)]
	[InlineData("1.5E-3", 0.0015)]
	public void AcceptedTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected);
	}

	// expected value is produced by the same call bound by C# compiler
	public static IEnumerable<object[]> OptionalCalls()
	{
		yield return new object[] { "DefaultsClass.OptionalDouble(1.0)", DefaultsClass.OptionalDouble(1.0) };
		yield return new object[] { "DefaultsClass.OptionalDouble(x: 1.0)", DefaultsClass.OptionalDouble(x: 1.0) };
		yield return new object[] { "DefaultsClass.OptionalDouble(1.0, 5.0)", DefaultsClass.OptionalDouble(1.0, 5.0) };
		yield return new object[] { "DefaultsClass.OptionalString()", DefaultsClass.OptionalString() };
		yield return new object[] { "DefaultsClass.OptionalNullString()", DefaultsClass.OptionalNullString() };
		yield return new object[] { "DefaultsClass.OptionalEnum()", DefaultsClass.OptionalEnum() };
		yield return new object[] { "DefaultsClass.OptionalNullableEnum()", DefaultsClass.OptionalNullableEnum() };
		yield return new object[] { "DefaultsClass.OptionalDecimal()", DefaultsClass.OptionalDecimal() };
		yield return new object[] { "DefaultsClass.OptionalNullableInt()", DefaultsClass.OptionalNullableInt() };
		yield return new object[] { "DefaultsClass.OptionalShort()", DefaultsClass.OptionalShort() };
		yield return new object[] { "DefaultsClass.OptionalDate()", DefaultsClass.OptionalDate() };
		yield return new object[] { "DefaultsClass.OptionalGeneric<int>()", DefaultsClass.OptionalGeneric<int>() };
		yield return new object[] { "DefaultsClass.OptionalAndParams()", DefaultsClass.OptionalAndParams() };
		yield return new object[] { "DefaultsClass.OptionalAndParams(1, 2, 3)", DefaultsClass.OptionalAndParams(1, 2, 3) };
		yield return new object[] { "new DefaultsClass().Value", new DefaultsClass().Value };
	}

	[Theory, MemberData(nameof(OptionalCalls))]
	public void OptionalParameterUsesDeclaredDefaultTest(string expression, object expected)
	{
		AssertEvaluates(expression, expected);
	}

	// trees saved by versions before 3.1.0 have wrong type or value format of numbers with exponent
	[Theory]
	[InlineData("System.Int32", "1e-3", 0.001)]
	[InlineData("System.Int32", "2E3", 2000.0)]
	[InlineData("System.Int32", "1e+3", 1000.0)]
	[InlineData("System.Int32", "15", 15)]
	public void StoredExponentConstantTest(string type, string value, object expected)
	{
		Assert.Equal(expected, EvaluateConstant(type, value));
	}
	[Fact]
	public void StoredDecimalExponentConstantTest()
	{
		Assert.Equal(1000m, EvaluateConstant("System.Decimal", "1e3"));
		Assert.Equal(0.0015m, EvaluateConstant("System.Decimal", "1.5e-3"));
		Assert.Equal(1.5m, EvaluateConstant("System.Decimal", "1.5"));
	}
	[Theory]
	[InlineData("System.Int32", "1e5+3")]
	[InlineData("System.Int32", "1e")]
	[InlineData("System.UInt32", "1e3")]
	[InlineData("System.Int64", "1e3")]
	public void StoredMalformedConstantTest(string type, string value)
	{
		Assert.Throws<ExpressionParserException>(() => EvaluateConstant(type, value));
	}

	private static object EvaluateConstant(string type, string value)
	{
		var node = new SyntaxTreeNode(new Dictionary<string, object> { { "expressionType", "Constant" }, { "type", type }, { "value", value } });
		var expression = (Expression<Func<object>>)new Binder(new ParameterExpression[0], typeof(object)).Bind(node);
		return expression.CompileAot(true)();
	}
	private static void AssertEvaluates(string expression, object expected)
	{
		var lambda = CSharpExpression.ParseFunc<object>(expression, TypesResolver);

		Assert.Equal(expected, lambda.CompileAot(true)());
		Assert.Equal(expected, lambda.Compile()());
	}
}

public class DefaultsClass
{
	public readonly int ReadOnlyField;
	public readonly int Value;
	public byte ByteField;
	public int[] Numbers = { 1, 2 };
	public int PrivateSetter { get; private set; }
	public int WithoutSetter => 1;

	public DefaultsClass(int value = 7)
	{
		this.Value = value;
		this.ReadOnlyField = value;
		this.PrivateSetter = value;
	}

	public static uint UInt() => 300;
	public static ulong ULong() => 300;
	public static ushort UShort() => 300;
	public static byte TakeByte(byte value) => value;
	public static short TakeShort(short value) => value;
	public static int TakeInt(int value) => value;
	public static long TakeLong(long value) => value;
	public static int TakeBytes(params byte[] values) => values.Length;
	public static string TakeNullableDecimal(decimal? value) => value == null ? "null" : value.Value.ToString();

	public static double OptionalDouble(double x, double y = 2) => x + y;
	public static string OptionalString(string value = "abc") => value;
	public static string OptionalNullString(string value = null) => value;
	public static DayOfWeek OptionalEnum(DayOfWeek value = DayOfWeek.Friday) => value;
	public static DayOfWeek? OptionalNullableEnum(DayOfWeek? value = DayOfWeek.Friday) => value;
	public static decimal OptionalDecimal(decimal value = 1.5m) => value;
	public static int? OptionalNullableInt(int? value = 3) => value;
	public static short OptionalShort(short value = 3) => value;
	public static DateTime OptionalDate(DateTime value = default) => value;
	public static string OptionalGeneric<T>(T value = default) => value.ToString();
	public static string OptionalAndParams(int value = 5, params int[] values) => value + ":" + values.Length;
}
