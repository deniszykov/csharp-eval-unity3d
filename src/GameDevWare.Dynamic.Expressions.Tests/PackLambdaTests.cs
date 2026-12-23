using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class PackLambdaTests
{
	public class Overloads
	{
		public readonly string Constructor;

		public Overloads(sbyte value) { this.Constructor = "sbyte"; }
		public Overloads(int value) { this.Constructor = "int"; }
		public Overloads(string value) { this.Constructor = "string"; }
		public Overloads(object value) { this.Constructor = "object"; }

		public string Join(int x, string y) { return x + y; }
	}
	public delegate int CustomDelegate(int left, int right);

	private static readonly ITypeResolver TypeResolver = new KnownTypeResolver(typeof(Overloads), typeof(Math), typeof(Func<int, int>), typeof(Enumerable));

	private static Expression<T> Repack<T>(Expression<T> expression)
	{
		return ExpressionPacker.UnpackLambda<T>(ExpressionPacker.Pack(expression), TypeResolver);
	}

	[Fact]
	public void LambdaParametersTest()
	{
		Assert.Equal(5, Repack<Func<int, int>>(x => x).Compile().Invoke(5));
		Assert.Equal(5, Repack<Func<int, int>>(x => x).CompileAot(true).Invoke(5));
		Assert.Equal(3, Repack<Func<int, int, int>>((a, b) => a - b).Compile().Invoke(5, 2));
		Assert.Equal(5, Repack<Func<int, object>>(x => Math.Max(x, 2)).Compile().Invoke(5));
		Assert.Equal("1a", Repack<Func<Overloads, int, string, string>>((o, x, y) => o.Join(x, y)).Compile().Invoke(new Overloads(1), 1, "a"));
	}
	[Fact]
	public void SwappedParameterNamesTest()
	{
		// names of the delegate parameters in different order
		Assert.Equal(3, Repack<CustomDelegate>((right, left) => right - left).Compile().Invoke(5, 2));
	}
	[Fact]
	public void ParameterNamesArePreservedTest()
	{
		Assert.Equal(new[] { "a", "b" }, Repack<Func<int, int, int>>((a, b) => a - b).Parameters.Select(p => p.Name).ToArray());
	}
	[Fact]
	public void NestedLambdaTest()
	{
		Assert.Equal(7, Repack<Func<int, Func<int, int>>>(x => y => x + y).Compile().Invoke(5).Invoke(2));
		Assert.Equal(3, Repack<Func<int[], int, int>>((values, x) => values.Count(v => v > x)).Compile().Invoke(new[] { 1, 2, 3, 4 }, 1));
	}
	[Fact]
	public void ConstructorOverloadsTest()
	{
		Assert.Equal("int", Repack<Func<int, Overloads>>(x => new Overloads(x)).Compile().Invoke(1).Constructor);
		Assert.Equal("sbyte", Repack<Func<sbyte, Overloads>>(x => new Overloads(x)).Compile().Invoke(1).Constructor);
		Assert.Equal("string", Repack<Func<Overloads>>(() => new Overloads("s")).Compile().Invoke().Constructor);
		Assert.Equal("object", Repack<Func<int, Overloads>>(x => new Overloads((object)x)).Compile().Invoke(1).Constructor);
		Assert.Equal("string", Repack<Func<Overloads>>(() => new Overloads("s")).CompileAot(true).Invoke().Constructor);
	}
}
