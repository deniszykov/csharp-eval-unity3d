using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class ExceptionPropagationTests
{
	public class Thrower : IEnumerable
	{
		public Thrower() { }
		public Thrower(int value) { throw new ArgumentException("constructor"); }

		public int Property { get { throw new ArgumentException("getter"); } set { throw new ArgumentException("setter"); } }
		public List<int> List { get { throw new ArgumentException("list getter"); } }
		public Thrower Nested { get { throw new ArgumentException("nested getter"); } }
		public Thrower Self { get { return this; } }

		public static int ManyArguments(int a, int b, int c, int d, int e) { throw new ArgumentException("method"); }
		public static int Params(params int[] values) { throw new ArgumentException("params"); }
		public static int Reflection() { throw new TargetInvocationException("user", new ArgumentException("inner")); }
		public static int Reflection(int a, int b, int c, int d, int e) { throw new TargetInvocationException("user", new ArgumentException("inner")); }
		public void Add(int value) { throw new ArgumentException("add"); }
		public IEnumerator GetEnumerator() { yield break; }

		public static Thrower operator +(Thrower left, Thrower right) { throw new ArgumentException("binary"); }
		public static Thrower operator -(Thrower value) { throw new ArgumentException("unary"); }
		public static explicit operator int(Thrower value) { throw new ArgumentException("conversion"); }
	}

	private static readonly Func<int, int> ThrowingDelegate = x => throw new ArgumentException("delegate");

	public static IEnumerable<object[]> ThrowingExpressions()
	{
		var expressions = new Expression<Func<Thrower, object>>[] {
			t => Thrower.ManyArguments(1, 2, 3, 4, 5),
			t => Thrower.Params(1, 2),
			t => Thrower.Reflection(),
			t => Thrower.Reflection(1, 2, 3, 4, 5),
			t => new Thrower(1),
			t => t.Property,
			t => new Thrower { Property = 1 },
			t => new Thrower { List = { 1 } },
			t => new Thrower { Nested = { Property = 1 } },
			t => new Thrower { Self = { 1 } },
			t => new Thrower { 1 },
			t => ThrowingDelegate(1),
			t => t + t,
			t => -t,
			t => (int)t,
		};
		return expressions.Select(e => new object[] { e.Body.ToString(), e });
	}

	[Theory]
	[MemberData(nameof(ThrowingExpressions))]
	public void SameExceptionTest(string name, Expression<Func<Thrower, object>> expression)
	{
		Assert.NotNull(name);

		var expected = Record.Exception(() => expression.Compile().Invoke(new Thrower()));
		Assert.NotNull(expected);

		foreach (var function in new[] { expression.CompileAot(), expression.CompileAot(true) })
		{
			var actual = Record.Exception(() => function(new Thrower()));

			Assert.IsType(expected.GetType(), actual);
			Assert.Equal(expected.Message, actual.Message);
		}
	}
}
