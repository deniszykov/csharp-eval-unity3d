using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using GameDevWare.Dynamic.Expressions.CSharp;
using Xunit;

namespace GameDevWare.Dynamic.Expressions.Tests;

public class NonPublicMembersTests
{
	private const TypeDiscoveryOptions NON_PUBLIC = TypeDiscoveryOptions.All | TypeDiscoveryOptions.NonPublicMembers;

	private static readonly Type[] KnownTypes = { typeof(AccessClass), typeof(AccessCollection) };

	public static IEnumerable<object[]> NonPublicExpressions()
	{
		yield return new object[] { "AccessClass.PrivateStatic()", "private static" };
		yield return new object[] { "AccessClass.InternalStatic()", "internal static" };
		yield return new object[] { "AccessClass.PrivateGeneric<int>()", "Int32" };
		yield return new object[] { "AccessClass.PrivateGeneric(1)", "Int32" };
		yield return new object[] { "AccessClass.PrivateStaticField", 1 };
		yield return new object[] { "AccessClass.PrivateConst", 2 };
		yield return new object[] { "new AccessClass().PrivateMethod()", "private" };
		yield return new object[] { "new AccessClass().ProtectedMethod()", "protected" };
		yield return new object[] { "new AccessClass().privateField", 3 };
		yield return new object[] { "new AccessClass().PrivateProperty", 4 };
		yield return new object[] { "new AccessClass().InternalProperty", 5 };
		yield return new object[] { "new AccessClass().PrivateGetter", 6 };
		yield return new object[] { "new AccessClass().privateDelegate()", 7 };
		yield return new object[] { "new AccessClass { privateField = 30 }.PublicSum()", 30 };
		yield return new object[] { "new AccessClass { PrivateSetter = 30 }.PrivateSetter", 30 };
		yield return new object[] { "new AccessClass { PrivateInner = { PublicField = 30 } }.PublicInnerValue()", 30 };
		yield return new object[] { "new AccessCollection { 1, 2 }.Count", 2 };
	}

	[Theory, MemberData(nameof(NonPublicExpressions))]
	public void NonPublicMembersAreHiddenByDefaultTest(string expression, object expected)
	{
		Assert.NotNull(expected);
		Assert.Throws<ExpressionParserException>(() => Parse(expression, new KnownTypeResolver(KnownTypes)));
		Assert.Throws<ExpressionParserException>(() => Parse(expression, new KnownTypeResolver(KnownTypes, null, TypeDiscoveryOptions.All)));
		Assert.Throws<ExpressionParserException>(() => Parse(expression, new TypeOnlyResolver(new KnownTypeResolver(KnownTypes, null, NON_PUBLIC))));
	}

	[Theory, MemberData(nameof(NonPublicExpressions))]
	public void NonPublicMembersOptionTest(string expression, object expected)
	{
		var resolver = new KnownTypeResolver(KnownTypes, null, NON_PUBLIC);

		Assert.Equal(expected, Parse(expression, resolver).CompileAot(true)());
		Assert.Equal(expected, Parse(expression, resolver).Compile()());

		// option of a backup resolver is respected as well as option of a wrapper
		Assert.Equal(expected, Parse(expression, new KnownTypeResolver(KnownTypes, new KnownTypeResolver(null, null, NON_PUBLIC))).CompileAot(true)());
		Assert.Equal(expected, Parse(expression, new KnownTypeResolver(null, new KnownTypeResolver(KnownTypes), NON_PUBLIC)).CompileAot(true)());

		// resolvers don't affect each other
		Assert.Throws<ExpressionParserException>(() => Parse(expression, new KnownTypeResolver(KnownTypes)));
	}

	[Theory]
	[InlineData("new AccessClass().PublicSum()", 3)]
	[InlineData("new AccessClass().PublicField", 8)]
	[InlineData("new AccessClass().PrivateSetter", 9)]
	[InlineData("new AccessClass { PrivateGetter = 10 }.PublicGetterValue()", 10)]
	[InlineData("new AccessClass().Overloaded(1)", "public object")]
	[InlineData("new AccessClass().ToString()", "text")]
	public void PublicMembersAreAccessibleTest(string expression, object expected)
	{
		Assert.Equal(expected, Parse(expression, new KnownTypeResolver(KnownTypes)).CompileAot(true)());
		Assert.Equal(expected, Parse(expression, new TypeOnlyResolver(new KnownTypeResolver(KnownTypes))).CompileAot(true)());
	}

	[Fact]
	public void GlobalObjectMembersTest()
	{
		var global = Expression.Constant(new AccessClass());

		Assert.Equal(8, CSharpExpression.ParseFunc<object>("PublicField", new KnownTypeResolver(KnownTypes), global).CompileAot(true)());
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>("privateField", new KnownTypeResolver(KnownTypes), global));
		Assert.Throws<ExpressionParserException>(() => CSharpExpression.ParseFunc<object>("PrivateMethod()", new KnownTypeResolver(KnownTypes), global));
	}

	[Fact]
	public void CustomResolverCouldAllowSpecificMembersTest()
	{
		var resolver = new SingleMemberResolver(new KnownTypeResolver(KnownTypes), "PrivateStatic");

		Assert.Equal("private static", Parse("AccessClass.PrivateStatic()", resolver).CompileAot(true)());
		Assert.Throws<ExpressionParserException>(() => Parse("AccessClass.InternalStatic()", resolver));
	}

	[Fact]
	public void ReadOnlyFieldIsNotAssignableWithOptionTest()
	{
		Assert.Throws<ExpressionParserException>(() => Parse("new AccessClass { ReadOnlyField = 1 }", new KnownTypeResolver(KnownTypes, null, NON_PUBLIC)));
	}

	[Theory, InlineData(false), InlineData(true)]
	public void PackedExpressionTest(bool allowed)
	{
		var packed = ExpressionPacker.Pack(Parse("new AccessClass().PrivateMethod()", new KnownTypeResolver(KnownTypes, null, NON_PUBLIC)));
		var resolver = new KnownTypeResolver(KnownTypes, null, allowed ? NON_PUBLIC : TypeDiscoveryOptions.All);

		if (allowed)
			Assert.Equal("private", ExpressionPacker.UnpackLambda<Func<object>>(packed, resolver).CompileAot(true)());
		else
			Assert.Throws<ExpressionParserException>(() => ExpressionPacker.UnpackLambda<Func<object>>(packed, resolver));
	}

	private static Expression<Func<object>> Parse(string expression, ITypeResolver typeResolver)
	{
		return CSharpExpression.ParseFunc<object>(expression, typeResolver);
	}

	private class TypeOnlyResolver : ITypeResolver
	{
		private readonly ITypeResolver typeResolver;

		public TypeOnlyResolver(ITypeResolver typeResolver)
		{
			this.typeResolver = typeResolver;
		}

		public bool TryGetType(TypeReference typeReference, out Type foundType) => this.typeResolver.TryGetType(typeReference, out foundType);
		public bool IsKnownType(Type type) => this.typeResolver.IsKnownType(type);
	}

	private sealed class SingleMemberResolver : TypeOnlyResolver, IMemberAccessResolver
	{
		private readonly string memberName;

		public SingleMemberResolver(ITypeResolver typeResolver, string memberName) : base(typeResolver)
		{
			this.memberName = memberName;
		}

		public bool IsNonPublicMemberAccessible(MemberInfo member) => member.Name == this.memberName;
	}
}

#pragma warning disable 169, 414, 649, IDE0044, IDE0051
public class AccessClass
{
	private const int PrivateConst = 2;
	private static int PrivateStaticField = 1;

	private int privateField = 3;
	private Func<int> privateDelegate = () => 7;
	public int PublicField = 8;
	public readonly int ReadOnlyField = 0;

	private AccessClass PrivateInner { get; set; }
	private int PrivateProperty { get; set; } = 4;
	internal int InternalProperty { get; set; } = 5;
	public int PrivateGetter { private get; set; } = 6;
	public int PrivateSetter { get; private set; } = 9;

	public AccessClass() : this(true) { }
	private AccessClass(bool createInner)
	{
		if (createInner) this.PrivateInner = new AccessClass(false);
	}

	private static string PrivateStatic() => "private static";
	internal static string InternalStatic() => "internal static";
	private static string PrivateGeneric<T>(T value = default) => typeof(T).Name;
	private string PrivateMethod() => "private";
	protected string ProtectedMethod() => "protected";

	public int PublicSum() => this.privateField;
	public int PublicGetterValue() => this.PrivateGetter;
	public int PublicInnerValue() => this.PrivateInner.PublicField;
	public string Overloaded(object value) => "public object";
	private string Overloaded(int value) => "private int";
	public override string ToString() => "text";
}

public class AccessCollection : IEnumerable
{
	private readonly List<int> items = new();

	public int Count => this.items.Count;

	internal void Add(int value) => this.items.Add(value);
	public IEnumerator GetEnumerator() => this.items.GetEnumerator();
}
