# vNext
BREAKING CHANGE: Expressions can use only public members of types. Private, protected and internal methods, fields and properties, and non-public accessors of public properties, are not available by default. Previously any expression could call or change them on every type it had access to. It also applies to unpacking of packed expressions and to custom `ITypeResolver` implementations.
To get the old behaviour create the type resolver with `TypeDiscoveryOptions.NonPublicMembers`, and don't use it for expressions from untrusted sources:
```csharp
var typeResolver = new KnownTypeResolver(new[] { typeof(MyType) }, null, TypeDiscoveryOptions.All | TypeDiscoveryOptions.NonPublicMembers);
CSharpExpression.Evaluate<int>("MyType.PrivateMethod()", typeResolver);
```
To add it to an existing resolver, including `AssemblyTypeResolver`, wrap it: `new KnownTypeResolver(null, existingResolver, TypeDiscoveryOptions.All | TypeDiscoveryOptions.NonPublicMembers)`.
To enable it for all calls without explicit type resolver, set such resolver to `Binder.DefaultTypeResolver` at startup.
Custom `ITypeResolver` should implement `IMemberAccessResolver` and return `true` for non-public members it allows.
BREAKING CHANGE: Arithmetic operations and conversions are not checked for overflow by default, as in C#: `(byte)x` with `x = 300` is `44`. Previously `OverflowException` was thrown. To get the old behaviour wrap the expression into `checked(...)`, or build the syntax tree with `ToSyntaxTree(checkedScope: true)` and bind it with `Binder`. `CSharpExpression.DEFAULT_CHECKED_SCOPE` is `false` now. Operations in already saved syntax trees and packed expressions stay checked.
BREAKING CHANGE: Overflow in constant expressions (`int.MaxValue + 1`, `(byte)300`) is an error during binding. Use `unchecked(...)` to truncate the value.
BREAKING CHANGE: Power operator `**` always returns `double`: `2 ** 0.5` is `1.414...`, `2 ** -1` is `0.5`. Previously result had the type of the left operand. To get the old result use a cast: `(int)(2 ** 3)`.
BREAKING CHANGE: Only `int` constants are implicitly converted to smaller types, and non-negative `long` constants to `ulong`, as in C#. `new int[] { 1L }` and `200u` for a `byte` parameter are errors, use an explicit cast.
feature: Added digit separators and binary literals: `1_000`, `0xFF_FF`, `0b1010`.
feature: Added `TypeDiscoveryOptions.NonPublicMembers` option. It is not a part of `TypeDiscoveryOptions.All`.
feature: Added `IMemberAccessResolver` interface for type resolvers which control access to non-public members.
fix: Object initializers can assign properties with non-public setter when `TypeDiscoveryOptions.NonPublicMembers` is set. It was not possible in 3.2.1.
fix: `ExpressionPacker` can pack and unpack calls of static methods, including extension methods. Previously packing of `Math.Max(1, 2)` failed with `ArgumentNullException`.
fix: `ExpressionPacker` can unpack calls of generic methods, and selects an overload by argument types when parameter names are the same.
fix: `ExpressionPacker` can unpack lambdas with parameters. Previously they failed to compile because names of the parameters were lost.
fix: `ExpressionPacker` selects a constructor overload by argument types when parameter names are the same.
fix: `-2147483648` is `int`, `-9223372036854775808` is `long`, and negated `uint` is `long`.
fix: Negative constants and constant expressions are implicitly converted to smaller types: `new short[] { -1 }`.
fix: Constant with explicit cast could lose the cast in method arguments: `unchecked((byte)300)` was passed as `300`.
fix: Out of range `decimal` literal is reported by the parser.
fix: Interpreted (AOT) expressions throw original exceptions of methods, constructors, properties and delegates instead of `TargetInvocationException`.

# 3.2.1
BREAKING CHANGE: Unsigned integers are no longer implicitly converted to a smaller or signed type (`uint` to `byte` or `int`, `ulong` to `long`), as in C#. Previously the value was silently truncated in method arguments, and since 3.2.0 in initializers. Use an explicit cast. Constants which fit the target type are still converted.
BREAKING CHANGE: Dot after a number without a digit after it is member access as in C#: `1.Equals(1)` works, `1.e3`, `1.d` and `1. + 2` are errors.
BREAKING CHANGE: Object initializers can't assign read-only fields and properties without public setter.
fix: Omitted optional parameters take their declared default value instead of `default(T)`.
fix: Real number literals with integer suffix (`1e3u`, `1.5l`) and without exponent digits (`1e`, `1e+`) are reported as errors by tokenizer.
fix: Constants with exponent from syntax trees saved by versions before 3.1.0 could be bound (`Int32` `"1e-3"` as `double`, `Decimal` `"1e3"`).
fix: Array of nullable type `int?[]`: `new int?[] { 1, null }`, `new int?[2]`, `(int?[])x`.
fix: Conversion with implicit operator to nullable type, e.g. `int` argument for `decimal?` parameter.

# 3.2.0
feature: Added `params` array support for calls of methods, extension methods, constructors, indexers and delegates: `String.Format("{0}{1}{2}{3}", 1, 2, 3, 4)`. Type arguments of generic `params T[]` methods are inferred from the passed values.
note: Overloads with `params` now compete with other overloads as in C#, so some calls may bind to a different, better matching overload. With equal match the overload without `params` array expansion is preferred.
fix: Values in object, collection and array initializers are converted to the type of the member, `Add` parameter or array element: `new C { DoubleField = 2 }`, `new List<object> { 1 }`, `new double[] { 1, 2 }`. Previously they failed to bind, and assigning a value type to an `object` or `T?` member could crash the process or store garbage when compiled with `Expression.Compile()`.

# 3.1.0
feature: Added extension method invocation and LINQ queries in expressions, with type argument inference for generic methods.
feature: Added hexadecimal integer literals (`0x1F`, `0xFFu`, `0x10L`, `0x10ul`).
feature: Added verbatim string literals (`@"c:\temp"`, `""` as escaped quote).
BREAKING CHANGE: Applied C# cast disambiguation rule. `(x) - 1` and `(x) + 1` are now binary operations, not casts. `(T)y` is a cast only if `T` is a keyword type (`int`, `int?`, `T[]`) or the token after `)` is `~`, `!`, `(`, identifier, literal, number or `new`. Write `(Int32)(-1)` or `(int)-1` instead of `(Int32)-1`.
BREAKING CHANGE: String escapes follow C#: added `\a`, `\v`, `\0`, `\U00000000`, `\x` takes 1-4 hex digits (`"\x038"` is `"8"`), removed non-C# decimal escapes like `"\112"`.
BREAKING CHANGE: `**` operator is right-associative and binds tighter than `*`, `/`, `%`: `2 ** 3 ** 2` is `512`, `2 * 3 ** 2` is `18`.
fix: Integer literals take the first fitting type per C# spec: `int`, `uint`, `long`, `ulong` (with `u` suffix: `uint`, `ulong`; with `l` suffix: `long`, `ulong`). Values beyond `ulong` report "Integral constant is too large".
fix: Exponent-only number literals are `double` (`1e5`, `2E3`). Exponent is allowed in `decimal` literals (`1e5m`).
fix: Exponent accepts a sign only right after `e`, so `1e5+3` is an addition.
fix: Keyword followed by a digit or `_` is part of an identifier (`is_valid`, `new_value`, `as_x`, `is2`).
fix: `?.` followed by a digit is a conditional with a short number (`x?.5:1`).
fix: Closing bracket must match the opening one, `(1 + 2]` and `a[0)` are errors now.
fix: Lambda is right-associative, curried lambdas `x => y => x` are supported.
fix: Expression nesting depth is limited to 256, deeply nested expressions throw `ExpressionParserException` instead of crashing with `StackOverflowException`. Errors deep inside nested expressions no longer exhaust the stack.
fix: Char literal must contain exactly one character.
fix: Correct line/column positions for identifiers, tokenizer errors and tokens after multiline string literals.
fix: `f(a < b, c > d)` is parsed as comparisons, not generic arguments.
fix: Cast to array type `(int[])x`, including jagged arrays.

# 3.0.2
feature: Added out/ref parameter write-back for Invoke node and AOT expression executor.
fix: Fixed multi-dimensional array packing/unpacking.
chore: Added better documentation.

# 3.0.1
fix: Added formatting of new expression types (Member Init/List Init) from the syntax tree.
fix: changed the name of `Assignment` binding name to `AssignmentBinding`, the code is backwards compatible with the old name.

# 3.0.0
BREAKING CHANGE: Changed the distribution form to Unity Package instead of a library.
feature: Added parser support for object initializers and collections initializers.
fix: fix for Mono failture to return underlying type code for Enum types
fix: fixed detection of IsByRefLike types in reflection on Mono.
chore: Increased C# language support to version 7.3 and formatted the code.
BREAKING CHANGE: Raised the minimum .NET Framework version to 4.6.
chore: Added new compilation targets to support modern .NET versions.

# 2.3.0
fix: fixed netcore related error with enumerable.empty<T>
feature: added  optional `global` parameter to all CSharpExpression methods to allow specify global object for expression.
test: removed flaky test with double.tostring() comparison
fix: fixed typo in `arg4Name` in `CSharpExpression.ParseFunc{4}` and `CSharpExpression.ParseAction{4}`

# 2.2.9
fix: fixed error with instantiated generic method on types (which is impossible in normal conditions, but fine for Unity AOT runtime).

# 2.2.8
- made AotCompilation.IsAotRuntime is mutable, this will allow to signal for AOT runtime and suppress further checks.

# 2.2.7
- added public CSharpExpression.Format method for SyntaxTreeNode

# 2.2.6
- changed order or SyntaxTreeNode fields and added "original C# expression" field to parsed AST.
- refactored C# expression rendering to support null-propagation expressions, type aliases (int, byte, object ...),
- renamed "Render" methods to "FormatAsCSharp". Now it is "formatting"
- moved c# "formatting" methods to CSharpExpression class
- mark old "Parse" functions as errors
- mark old "Render" methods as obsolete
- renamed CSharpExpressionFormatter to CSharpExpressionFormatter
- fixed indexer experssion rendering
- refactored NameUtils to properly render C# type names

# 2.2.5
renamed ParseTreeNode.Lexeme to .Token
renamed few member of TokenType for better clarity
added documentation file in Unity project assets
changed 'propertyOrFieldName' attribute to 'name' in SyntaxTreeNode
renamed PropertyOfFieldBinder to MemberBinder
changed 'PropertyOrField' expression type to 'MemberResolve' in SyntaxTreeNode
added backward compatibility checks in all related classes

# 2.2.4
added protection against wrong expressions like 'a b' which later bound as 'b'
fixed some tokenization errors:
- 'issa'scanned as 'is'[Operator] and 'sa'[Identifier], now as 'issa'
- '.09' scanned as '.'[Operator] and '09'[Number], now as '0.09'
- '0.1x' scanned as '0.1'[Number] and 'x'[Identifier], now cause error
added method call support for numbers (example 1.ToString())
added short number notation (examples '.9' for '0.9')
added '@' prefix for identifiers (example '@is') https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/tokens/verbatim
done small Tokenizer optimization (reduced string allocation during scanning)

# 2.2.3
added ExpressionPacker type. This type allows packing/unpacking expressions into primitive structures (Dictionaries, Arrays...). These structures  could be serialized and wired by network or stored for future use.
added better error message for some binding cases
denying call to 'Type.InvokeMember' if 'Type' is not within 'known types'.

# 2.2.2
* fixed conditional operator (a ? b : c) parsing with method call in place of 'b'

# 2.2.1
* fixed IL2CPP compilation error due _Attribute interface complilation failure
* added few interfaces to AOT.cs file for better AOT coverage

# 2.2.0
Features
* added support for void expressions (Action<> delegates)
* added support of '.NET Standart 1.3' and '.NET Core 2.0' platforms
