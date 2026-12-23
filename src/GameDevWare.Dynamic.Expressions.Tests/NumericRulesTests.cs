using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public static class Num
{
	public const int CONST = 5;
	public static readonly int ReadOnly = 5;

	public static byte TakeByte(byte value) { return value; }
	public static short TakeShort(short value) { return value; }
	public static int TakeInt(int value) { return value; }
	public static ulong TakeULong(ulong value) { return value; }
	public static int Int(int value) { return value; }
	public static long Long(long value) { return value; }
}

public class NumericRulesTests
{
	private static readonly ITypeResolver TypeResolver = new KnownTypeResolver(typeof(Num));

	private static void AssertResult(string expression, object expected)
	{
		var parsed = CSharpExpression.ParseFunc<object>(expression, TypeResolver);
		foreach (var actual in new[] { parsed.Compile().Invoke(), parsed.CompileAot(true).Invoke() })
		{
			Assert.Equal(expected, actual);
			Assert.Equal(expected.GetType(), actual.GetType());
		}

		// formatted expression has the same result
		var formatted = CSharpExpression.Format(parsed.Body);
		Assert.Equal(expected, CSharpExpression.ParseFunc<object>(formatted, TypeResolver).Compile().Invoke());

		// packed too
		var packed = ExpressionPacker.Pack(parsed);
		Assert.Equal(expected, ExpressionPacker.UnpackLambda<Func<object>>(packed, TypeResolver).Compile().Invoke());
	}
	private static void AssertBindError(string expression)
	{
		var syntaxTree = Parser.Parse(Tokenizer.Tokenize(expression)).ToSyntaxTree(cSharpExpression: expression); // parsed without errors
		var error = Assert.Throws<ExpressionParserException>(() => new Binder(typeof(Func<object>), TypeResolver).Bind(syntaxTree));
		Assert.DoesNotContain("Unable to resolve", error.Message); // error is not about 'Num' or types
	}
	private static void AssertParseError(string expression)
	{
		Assert.Throws<ExpressionParserException>(() => Parser.Parse(Tokenizer.Tokenize(expression)).ToSyntaxTree());
	}

	[Theory]
	[InlineData("0x_1F", 31)]
	[InlineData("0xFF_FFu", 65535u)]
	[InlineData("0b101", 5)]
	[InlineData("0B_1_0ul", 2ul)]
	[InlineData("0b1lu", 1ul)]
	[InlineData("0b1L", 1L)]
	[InlineData("0b1111_1111_1111_1111_1111_1111_1111_1111", uint.MaxValue)]
	[InlineData("0b0_1111111111111111111111111111111111111111111111111111111111111111", ulong.MaxValue)]
	[InlineData("1_000", 1000)]
	[InlineData("1__0", 10)]
	[InlineData("1_0.0_1", 10.01)]
	[InlineData("1e1_0", 1e10)]
	[InlineData("1_0f", 10f)]
	[InlineData("1_0+2_0", 30)]
	public void DigitSeparatorAndBinaryLiteralTest(string expression, object expected) { AssertResult(expression, expected); }

	[Theory]
	[InlineData("1_")]
	[InlineData("1_.5")]
	[InlineData("1_e5")]
	[InlineData("1e_5")]
	[InlineData("1e5_")]
	[InlineData("1_f")]
	[InlineData("0x1F_")]
	[InlineData("0x_")]
	[InlineData("0b")]
	[InlineData("0b2")]
	[InlineData("0b1_")]
	[InlineData("0b1_u")]
	[InlineData("0b11111111111111111111111111111111111111111111111111111111111111111")]
	[InlineData("79228162514264337593543950336m")]
	[InlineData("1e29m")]
	public void InvalidNumberTest(string expression) { AssertParseError(expression); }

	[Fact]
	public void DigitSeparatorAfterDotTest()
	{
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>("1._5")); // member access
	}

	[Fact]
	public void DigitSeparatorPositionTest()
	{
		var tokens = Tokenizer.Tokenize("1_000 + 0b_1").ToList();

		Assert.Equal(new[] { "1000", "+", "0b1" }, tokens.Select(t => t.Value).ToArray());
		Assert.Equal(new[] { 1, 7, 9 }, tokens.Select(t => t.ColumnNumber).ToArray());
	}

	[Fact]
	public void DecimalRangeTest()
	{
		AssertResult("79228162514264337593543950335m", decimal.MaxValue);
		AssertResult("-79228162514264337593543950335m", decimal.MinValue);
		AssertResult("1000e-30m", 0.0000000000000000000000000010m);
	}

	[Theory]
	[InlineData("-2147483648", int.MinValue)]
	[InlineData("- 2147483648", int.MinValue)]
	[InlineData("-9223372036854775808", long.MinValue)]
	[InlineData("-9223372036854775808L", long.MinValue)]
	[InlineData("-(2147483648)", -2147483648L)]
	[InlineData("-2147483648u", -2147483648L)]
	[InlineData("-1u", -1L)]
	[InlineData("-2147483648 + 1", -2147483647)]
	[InlineData("(-2147483648).ToString()", "-2147483648")]
	public void NegateTest(string expression, object expected) { AssertResult(expression, expected); }

	[Theory]
	[InlineData("-1ul")]
	[InlineData("-9223372036854775808ul")]
	[InlineData("-(9223372036854775808)")]
	public void NegateUInt64Test(string expression) { AssertBindError(expression); }

	[Theory]
	[InlineData("new short[] { -1 }[0]", (short)-1)]
	[InlineData("new sbyte[] { -128 }[0]", (sbyte)-128)]
	[InlineData("Num.TakeShort(-1)", (short)-1)]
	[InlineData("Num.TakeByte(1 + 2)", (byte)3)]
	[InlineData("Num.TakeByte(Num.CONST)", (byte)5)]
	[InlineData("new byte[] { 1 }[0]", (byte)1)]
	[InlineData("Num.TakeByte(200)", (byte)200)]
	[InlineData("new ulong[] { 1L }[0]", 1ul)]
	[InlineData("Num.TakeULong(1)", 1ul)]
	[InlineData("new double[] { -1L }[0]", -1.0)]
	[InlineData("Num.TakeInt(unchecked((byte)300))", 44)]
	public void ConstantConversionTest(string expression, object expected) { AssertResult(expression, expected); }

	[Theory]
	[InlineData("new byte[] { -1 }")]
	[InlineData("new uint[] { -1 }")]
	[InlineData("new ulong[] { -1 }")]
	[InlineData("new ulong[] { -1L }")]
	[InlineData("new short[] { 40000 }")]
	[InlineData("new short[] { -40000 }")]
	[InlineData("new int[] { 1L }")]
	[InlineData("new byte[] { 1L }")]
	[InlineData("Num.TakeInt(1L)")]
	[InlineData("Num.TakeInt((long)1)")]
	[InlineData("Num.TakeByte(200u)")]
	[InlineData("Num.TakeByte(Num.ReadOnly)")]
	public void RejectedConstantConversionTest(string expression) { AssertBindError(expression); }

	[Theory]
	[InlineData("2 ** 0.5", 1.4142135623730951)]
	[InlineData("2.0 ** 2", 4.0)]
	[InlineData("2 ** 3", 8.0)]
	[InlineData("2 ** -1", 0.5)]
	[InlineData("2m ** 2", 4.0)]
	[InlineData("2f ** 2", 4.0)]
	[InlineData("2ul ** 2", 4.0)]
	[InlineData("(int?)2 ** 2", 4.0)]
	[InlineData("(int)(2 ** 3)", 8)]
	public void PowerTest(string expression, object expected) { AssertResult(expression, expected); }

	[Fact]
	public void PowerTypeTest()
	{
		Assert.Equal(typeof(double), Bind("2 ** 3").Type);
		Assert.Equal(typeof(double?), Bind("(int?)2 ** 0.5").Type);
		Assert.Equal(typeof(double?), Bind("2 ** default(int?)").Type);
		Assert.Equal(8, CSharpExpression.Evaluate<int>("2 ** 3"));
	}
	private static Expression Bind(string expression)
	{
		var body = CSharpExpression.ParseFunc<object>(expression, TypeResolver).Body;
		return ((UnaryExpression)body).Operand; // conversion to object
	}

	[Theory]
	[InlineData("(byte)Num.Int(300)", (byte)44)]
	[InlineData("unchecked((byte)Num.Int(300))", (byte)44)]
	[InlineData("Num.Int(2147483647) + 1", int.MinValue)]
	[InlineData("Num.Int(2147483647) * 2", -2)]
	[InlineData("-Num.Int(-2147483648)", int.MinValue)]
	[InlineData("Num.Long(9223372036854775807) + 1", long.MinValue)]
	[InlineData("unchecked(int.MaxValue + 1)", int.MinValue)]
	[InlineData("unchecked(int.MaxValue + 1) + 1", int.MinValue + 1)]
	[InlineData("unchecked((byte)300)", (byte)44)]
	[InlineData("unchecked((byte?)300)", (byte)44)]
	[InlineData("(byte?)200", (byte)200)]
	[InlineData("unchecked((uint)-1)", uint.MaxValue)]
	[InlineData("checked(1 + unchecked((byte)300))", 45)]
	[InlineData("(int)3.9", 3)]
	[InlineData("(byte)255.9", (byte)255)]
	public void UncheckedByDefaultTest(string expression, object expected)
	{
		AssertResult(expression, expected);
	}

	[Theory]
	[InlineData("checked((byte)Num.Int(300))")]
	[InlineData("checked(Num.Int(2147483647) + 1)")]
	[InlineData("checked(Num.Int(2147483647) * 2)")]
	[InlineData("checked(-Num.Int(-2147483648))")]
	[InlineData("unchecked(checked((byte)Num.Int(300)))")]
	public void CheckedScopeTest(string expression)
	{
		var parsed = CSharpExpression.ParseFunc<object>(expression, TypeResolver);

		Assert.Throws<OverflowException>(() => parsed.Compile().Invoke());
		Assert.Throws<OverflowException>(() => parsed.CompileAot(true).Invoke());
	}

	[Theory]
	[InlineData("int.MaxValue + 1")]
	[InlineData("1 + int.MaxValue")]
	[InlineData("2147483647 * 2 + Num.Int(1)")]
	[InlineData("-2147483648 - 1")]
	[InlineData("0u - 1u")]
	[InlineData("9223372036854775807 + 1")]
	[InlineData("9223372036854775807 * 3")]
	[InlineData("18446744073709551615ul + 1ul")]
	[InlineData("-(-2147483648)")]
	[InlineData("-2147483648 / -1")]
	[InlineData("(byte)300")]
	[InlineData("(byte)-1")]
	[InlineData("(byte?)300")]
	[InlineData("(int)3e10")]
	[InlineData("(byte)256.0")]
	[InlineData("(decimal)1e30")]
	[InlineData("79228162514264337593543950335m + 1m")]
	[InlineData("checked(int.MaxValue + 1)")]
	[InlineData("unchecked(checked(int.MaxValue + 1))")]
	[InlineData("new byte[] { (byte)300 }")]
	public void ConstantOverflowTest(string expression) { AssertBindError(expression); }

	[Fact]
	public void DefaultScopeOfSyntaxTreeTest()
	{
		var checkedTree = Parser.Parse(Tokenizer.Tokenize("(byte)Num.Int(300)")).ToSyntaxTree(true);
		var function = (Expression<Func<object>>)new Binder(typeof(Func<object>), TypeResolver).Bind(checkedTree);

		Assert.Throws<OverflowException>(() => function.Compile().Invoke());
	}

	[Fact]
	public void LongConstantExpressionTest()
	{
		var expression = string.Join(" + ", Enumerable.Repeat("1", 300).ToArray());

		Assert.Equal(300, CSharpExpression.Evaluate<int>(expression));
	}
}
