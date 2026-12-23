using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.CSharp
{
	/// <summary>
	///     Helper class allowing conversion from <see cref="ParseTreeNode" /> to <see cref="SyntaxTreeNode" />.
	/// </summary>
	public static class SyntaxTreeBuilder
	{
		[Flags]
		internal enum TypeNameOptions
		{
			None = 0,
			Aliases = 0x1 << 0,
			ShortNames = 0x1 << 1,
			Arrays = 0x1 << 2,

			All = Aliases | ShortNames | Arrays
		}

		private static readonly Dictionary<int, string> ExpressionTypeByToken;

		static SyntaxTreeBuilder()
		{
			ExpressionTypeByToken = new Dictionary<int, string> {
				{ (int)TokenType.Resolve, Constants.EXPRESSION_TYPE_MEMBER_RESOLVE },
				{ (int)TokenType.NullResolve, Constants.EXPRESSION_TYPE_MEMBER_RESOLVE },
				{ (int)TokenType.Identifier, Constants.EXPRESSION_TYPE_MEMBER_RESOLVE },
				{ (int)TokenType.Literal, Constants.EXPRESSION_TYPE_CONSTANT },
				{ (int)TokenType.Number, Constants.EXPRESSION_TYPE_CONSTANT },
				{ (int)TokenType.Convert, Constants.EXPRESSION_TYPE_CONVERT },
				{ (int)TokenType.Group, Constants.EXPRESSION_TYPE_GROUP },
				{ (int)TokenType.UncheckedScope, Constants.EXPRESSION_TYPE_UNCHECKED_SCOPE },
				{ (int)TokenType.CheckedScope, Constants.EXPRESSION_TYPE_CHECKED_SCOPE },
				{ (int)TokenType.Plus, Constants.EXPRESSION_TYPE_UNARY_PLUS },
				{ (int)TokenType.Minus, Constants.EXPRESSION_TYPE_NEGATE },
				{ (int)TokenType.Not, Constants.EXPRESSION_TYPE_NOT },
				{ (int)TokenType.Complement, Constants.EXPRESSION_TYPE_COMPLEMENT },
				{ (int)TokenType.Division, Constants.EXPRESSION_TYPE_DIVIDE },
				{ (int)TokenType.Multiplication, Constants.EXPRESSION_TYPE_MULTIPLY },
				{ (int)TokenType.Power, Constants.EXPRESSION_TYPE_POWER },
				{ (int)TokenType.Modulo, Constants.EXPRESSION_TYPE_MODULO },
				{ (int)TokenType.Add, Constants.EXPRESSION_TYPE_ADD },
				{ (int)TokenType.Subtract, Constants.EXPRESSION_TYPE_SUBTRACT },
				{ (int)TokenType.LeftShift, Constants.EXPRESSION_TYPE_LEFT_SHIFT },
				{ (int)TokenType.RightShift, Constants.EXPRESSION_TYPE_RIGHT_SHIFT },
				{ (int)TokenType.GreaterThan, Constants.EXPRESSION_TYPE_GREATER_THAN },
				{ (int)TokenType.GreaterThanOrEquals, Constants.EXPRESSION_TYPE_GREATER_THAN_OR_EQUAL },
				{ (int)TokenType.LesserThan, Constants.EXPRESSION_TYPE_LESS_THAN },
				{ (int)TokenType.LesserThanOrEquals, Constants.EXPRESSION_TYPE_LESS_THAN_OR_EQUAL },
				{ (int)TokenType.Is, Constants.EXPRESSION_TYPE_TYPE_IS },
				{ (int)TokenType.As, Constants.EXPRESSION_TYPE_TYPE_AS },
				{ (int)TokenType.EqualsTo, Constants.EXPRESSION_TYPE_EQUAL },
				{ (int)TokenType.NotEqualsTo, Constants.EXPRESSION_TYPE_NOT_EQUAL },
				{ (int)TokenType.And, Constants.EXPRESSION_TYPE_AND },
				{ (int)TokenType.Or, Constants.EXPRESSION_TYPE_OR },
				{ (int)TokenType.Xor, Constants.EXPRESSION_TYPE_EXCLUSIVE_OR },
				{ (int)TokenType.AndAlso, Constants.EXPRESSION_TYPE_AND_ALSO },
				{ (int)TokenType.OrElse, Constants.EXPRESSION_TYPE_OR_ELSE },
				{ (int)TokenType.Coalesce, Constants.EXPRESSION_TYPE_COALESCE },
				{ (int)TokenType.Conditional, Constants.EXPRESSION_TYPE_CONDITION },
				{ (int)TokenType.Call, Constants.EXPRESSION_TYPE_INVOKE },
				{ (int)TokenType.Typeof, Constants.EXPRESSION_TYPE_TYPE_OF },
				{ (int)TokenType.Default, Constants.EXPRESSION_TYPE_DEFAULT },
				{ (int)TokenType.New, Constants.EXPRESSION_TYPE_NEW },
				{ (int)TokenType.LeftBracket, Constants.EXPRESSION_TYPE_INDEX },
				{ (int)TokenType.Lambda, Constants.EXPRESSION_TYPE_LAMBDA },
				{ (int)TokenType.MemberOrListInit, Constants.EXPRESSION_TYPE_MEMBER_INIT }
			};
		}

		/// <summary>
		///     Convert <see cref="ParseTreeNode" /> to <see cref="SyntaxTreeNode" /> which is bindable on
		///     <see cref="System.Linq.Expressions.Expression" /> tree.
		/// </summary>
		/// <param name="parseNode">Parse tree node.</param>
		/// <param name="checkedScope">
		///     Numeric operation scope. Checked mean - no number overflow is allowed. Unchecked mean -
		///     overflow is allowed.
		/// </param>
		/// <param name="cSharpExpression">Original C# expression from which this AST was build.</param>
		/// <returns>Prepared <see cref="SyntaxTreeNode" /> representing <see cref="ParseTreeNode" />.</returns>
		public static SyntaxTreeNode ToSyntaxTree
			(this ParseTreeNode parseNode, bool checkedScope = CSharpExpression.DEFAULT_CHECKED_SCOPE, string cSharpExpression = null)
		{
			if (parseNode == null) throw new ArgumentNullException(nameof(parseNode));

			try
			{
				if (!ExpressionTypeByToken.TryGetValue((int)parseNode.Type, out var expressionType))
					throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKENTYPE, parseNode.Type), parseNode);

				var syntaxNode = new Dictionary<string, object>(6) {
					{ Constants.EXPRESSION_TYPE_ATTRIBUTE, expressionType }
				};

				switch (parseNode.Type)
				{
					case TokenType.NullResolve:
					case TokenType.Resolve:
						ToResolveNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.Identifier:
						ToIdentifierNode(parseNode, syntaxNode);
						break;
					case TokenType.Literal:
						syntaxNode[Constants.TYPE_ATTRIBUTE] = !string.IsNullOrEmpty(parseNode.Value) && parseNode.Value[0] == '\'' ? typeof(char).FullName :
							typeof(string).FullName;
						syntaxNode[Constants.VALUE_ATTRIBUTE] = UnescapeAndUnquote(parseNode.Value, parseNode.Token);
						break;
					case TokenType.Number:
						ToNumberNode(parseNode, syntaxNode);
						break;
					case TokenType.Convert:
						ToConvertNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.CheckedScope:
						CheckNode(parseNode, 1);

						// ReSharper disable once RedundantArgumentDefaultValue
						syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(true);
						break;
					case TokenType.UncheckedScope:
						CheckNode(parseNode, 1);
						syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(false);
						break;
					case TokenType.As:
					case TokenType.Is:
						CheckNode(parseNode, 2);
						syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
						syntaxNode[Constants.TYPE_ATTRIBUTE] = ToTypeName(parseNode[1], TypeNameOptions.All);
						break;
					case TokenType.Default:
					case TokenType.Typeof:
						CheckNode(parseNode, 1);
						syntaxNode[Constants.TYPE_ATTRIBUTE] = ToTypeName(parseNode[0], TypeNameOptions.All);
						break;
					case TokenType.Group:
					case TokenType.Plus:
					case TokenType.Minus:
					case TokenType.Not:
					case TokenType.Complement:
						CheckNode(parseNode, 1);
						if (parseNode.Type == TokenType.Minus && IsMinValueLiteral(parseNode[0]))
						{
							ToMinValueNode(parseNode[0], syntaxNode);
							break;
						}

						syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
						if (checkedScope && parseNode.Type == TokenType.Minus)
							syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] += Constants.EXPRESSION_TYPE_CHECKED_SUFFIX;
						break;
					case TokenType.Division:
					case TokenType.Multiplication:
					case TokenType.Power:
					case TokenType.Modulo:
					case TokenType.Add:
					case TokenType.Subtract:
					case TokenType.LeftShift:
					case TokenType.RightShift:
					case TokenType.GreaterThan:
					case TokenType.GreaterThanOrEquals:
					case TokenType.LesserThan:
					case TokenType.LesserThanOrEquals:
					case TokenType.EqualsTo:
					case TokenType.NotEqualsTo:
					case TokenType.And:
					case TokenType.Or:
					case TokenType.Xor:
					case TokenType.AndAlso:
					case TokenType.OrElse:
					case TokenType.Coalesce:
						ToBinaryNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.Conditional:
						ToConditionalNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.Lambda:
						ToLambdaNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.Call:
						ToCallNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.New:
						ToNewNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.MemberOrListInit:
						ToMemberOrListInitNode(parseNode, checkedScope, syntaxNode);
						break;
					case TokenType.None:
					case TokenType.Colon:
					case TokenType.Comma:
					case TokenType.Initializers:
					case TokenType.LeftParentheses:
					case TokenType.RightParentheses:
					case TokenType.RightCurlyBracket:
					case TokenType.LeftBracket:
					case TokenType.NullIndex:
					case TokenType.RightBracket:
					case TokenType.Arguments:
					case TokenType.Assignment:
					case TokenType.LeftCurlyBracket:
					default:
						throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKENWHILEBUILDINGTREE, parseNode.Type),
							parseNode);
				}

				if (!string.IsNullOrEmpty(cSharpExpression)) syntaxNode.Add(Constants.EXPRESSION_ORIGINAL_C_SHARP, cSharpExpression);

				syntaxNode.Add(Constants.EXPRESSION_POSITION, parseNode.Token.Position);

				return new SyntaxTreeNode(syntaxNode);
			}
			// filter instead of catch-and-rethrow: nested rethrows on every recursion level consume a lot of stack
			catch (Exception exception) when (IsWrappableException(exception))
			{
				throw new ExpressionParserException(exception.Message, exception, parseNode);
			}
		}
		private static bool IsWrappableException(Exception exception)
		{
			if (exception is ExpressionParserException)
				return false;
#if !NETSTANDARD
			if (exception is System.Threading.ThreadAbortException)
				return false;
#endif
			return true;
		}
		private static void ToMemberOrListInitNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2, TokenType.New, TokenType.Initializers);

			var newObjParseNode = parseNode[0];
			var bindingsOrInitNodes = parseNode[1];
			var isMemberInit = bindingsOrInitNodes.Any(node => node.Type == TokenType.Assignment);

			if (newObjParseNode.Count >= 2 && newObjParseNode[1].Value == "[")
			{
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_NEW_ARRAY_INIT;
				syntaxNode[Constants.TYPE_ATTRIBUTE] = ToTypeName(newObjParseNode[0], TypeNameOptions.All);
				syntaxNode[Constants.INITIALIZERS_ATTRIBUTE] = ToListInitializers(bindingsOrInitNodes, checkedScope);
			}
			else if (isMemberInit)
			{
				var newObjSyntaxNode = new Dictionary<string, object>(6) {
					[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_NEW
				};
				ToNewNode(newObjParseNode, checkedScope, newObjSyntaxNode);

				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_MEMBER_INIT;
				syntaxNode[Constants.NEW_ATTRIBUTE] = newObjSyntaxNode;
				syntaxNode[Constants.BINDINGS_ATTRIBUTE] = ToMemberBindings(bindingsOrInitNodes, checkedScope);
			}
			else
			{
				var newObjSyntaxNode = new Dictionary<string, object>(6) {
					[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_NEW
				};
				ToNewNode(newObjParseNode, checkedScope, newObjSyntaxNode);

				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_LIST_INIT;
				syntaxNode[Constants.NEW_ATTRIBUTE] = newObjSyntaxNode;
				syntaxNode[Constants.INITIALIZERS_ATTRIBUTE] = ToElementInitBindings(bindingsOrInitNodes, checkedScope);
			}
		}
		private static Dictionary<string, object> ToElementInitBindings(IEnumerable<ParseTreeNode> initializerNodes, bool checkedScope)
		{
			var elemInitSyntaxNodes = new Dictionary<string, object>();
			foreach (var initializerNode in initializerNodes)
			{
				if (initializerNode.Type == TokenType.Assignment)
					throw new ExpressionParserException(Resources.EXCEPTION_PARSER_UNEXPECTEDMEMBERINITIALIZERINLISTINITIALIZERS, initializerNode);

				var elemInitSyntaxNode = new Dictionary<string, object>(2) {
					[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_ELEMENT_INIT_BINDING
				};
				if (initializerNode.Type == TokenType.Initializers)
					elemInitSyntaxNode[Constants.INITIALIZERS_ATTRIBUTE] = ToListInitializers(initializerNode, checkedScope);
				else
				{
					elemInitSyntaxNode[Constants.INITIALIZERS_ATTRIBUTE] = new Dictionary<string, object> {
						{ "0", initializerNode.ToSyntaxTree(checkedScope) }
					};
				}

				elemInitSyntaxNodes.Add(Constants.GetIndexAsString(elemInitSyntaxNodes.Count), elemInitSyntaxNode);
			}

			return elemInitSyntaxNodes;
		}
		private static Dictionary<string, object> ToListInitializers(IEnumerable<ParseTreeNode> initializerNodes, bool checkedScope)
		{
			var initExpressionTree = new Dictionary<string, object>();
			foreach (var initializerNode in initializerNodes)
			{
				if (initializerNode.Type == TokenType.Assignment)
					throw new ExpressionParserException(Resources.EXCEPTION_PARSER_UNEXPECTEDMEMBERINITIALIZERINLISTINITIALIZERS, initializerNode);

				initExpressionTree.Add(Constants.GetIndexAsString(initExpressionTree.Count), initializerNode.ToSyntaxTree(checkedScope));
			}

			return initExpressionTree;
		}
		private static Dictionary<string, object> ToMemberBindings(IEnumerable<ParseTreeNode> initializerNodes, bool checkedScope)
		{
			var bindings = new Dictionary<string, object>();
			foreach (var initializerNode in initializerNodes)
			{
				if (initializerNode.Type != TokenType.Assignment)
					throw new ExpressionParserException(Resources.EXCEPTION_PARSER_UNEXPECTEDLISTINITIALIZERINMEMBERINITIALIZERS, initializerNode);

				CheckNode(initializerNode, 2, TokenType.Identifier);

				var memberName = initializerNode[0].Value;
				var initializerValueNode = initializerNode[1];
				var isSubInitializer = initializerValueNode.Type == TokenType.Initializers;
				var isSubMemberInit = isSubInitializer && initializerValueNode.Any(node => node.Type == TokenType.Assignment);
				var bindingSyntaxNode = new Dictionary<string, object>(6) {
					[Constants.NAME_ATTRIBUTE] = memberName
				};
				if (isSubInitializer && isSubMemberInit)
				{
					bindingSyntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_MEMBER_BINDING;
					bindingSyntaxNode[Constants.BINDINGS_ATTRIBUTE] = ToMemberBindings(initializerValueNode, checkedScope);
				}
				else if (isSubInitializer)
				{
					bindingSyntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_LIST_BINDING;
					bindingSyntaxNode[Constants.INITIALIZERS_ATTRIBUTE] = ToElementInitBindings(initializerValueNode, checkedScope);
				}
				else
				{
					bindingSyntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_ASSIGNMENT_BINDING;
					bindingSyntaxNode[Constants.EXPRESSION_ATTRIBUTE] = initializerValueNode.ToSyntaxTree(checkedScope);
				}

				bindings.Add(Constants.GetIndexAsString(bindings.Count), bindingSyntaxNode);
			}

			return bindings;
		}

		private static void ToNewNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2, TokenType.None, TokenType.Arguments);

			if (parseNode[1].Value == "[")
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_NEW_ARRAY_BOUNDS;

			syntaxNode[Constants.TYPE_ATTRIBUTE] = ToTypeName(parseNode[0], TypeNameOptions.All);
			syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareArguments(parseNode, 1, checkedScope);
		}
		private static void ToCallNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 1);

			var isNullPropagation = false;
			if (parseNode.Value == "[" || parseNode.Value == "?[")
			{
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = ExpressionTypeByToken[(int)TokenType.LeftBracket];
				isNullPropagation = parseNode.Value == "?[";
			}

			syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareArguments(parseNode, 1, checkedScope);
			syntaxNode[Constants.USE_NULL_PROPAGATION_ATTRIBUTE] = isNullPropagation ? Constants.TrueObject : Constants.FalseObject;
		}
		private static void ToLambdaNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2, TokenType.Arguments);
			syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[1].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareArguments(parseNode, 0, checkedScope);
		}
		private static void ToConditionalNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 3);
			syntaxNode[Constants.TEST_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.IF_TRUE_ATTRIBUTE] = parseNode[1].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.IF_FALSE_ATTRIBUTE] = parseNode[2].ToSyntaxTree(checkedScope);
		}
		private static void ToBinaryNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2);
			syntaxNode[Constants.LEFT_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.RIGHT_ATTRIBUTE] = parseNode[1].ToSyntaxTree(checkedScope);
			if (checkedScope && (parseNode.Type == TokenType.Add || parseNode.Type == TokenType.Multiplication || parseNode.Type == TokenType.Subtract))
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] += Constants.EXPRESSION_TYPE_CHECKED_SUFFIX;
		}
		private static void ToConvertNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2);
			syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[1].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.TYPE_ATTRIBUTE] = ToTypeName(parseNode[0], TypeNameOptions.All);
			if (checkedScope)
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] += Constants.EXPRESSION_TYPE_CHECKED_SUFFIX;
		}
		private static void ToNumberNode(ParseTreeNode parseNode, Dictionary<string, object> syntaxNode)
		{
			if (parseNode.Value.StartsWith("0x", StringComparison.Ordinal))
			{
				ToHexNumberNode(parseNode, syntaxNode);
				return;
			}

			if (parseNode.Value.StartsWith("0b", StringComparison.Ordinal))
			{
				ToBinaryNumberNode(parseNode, syntaxNode);
				return;
			}

			var floatTrait = parseNode.Value.IndexOf('f') >= 0;
			var doubleTrait = parseNode.Value.IndexOf('.') >= 0 || parseNode.Value.IndexOf('d') >= 0 || parseNode.Value.IndexOf('e') >= 0;
			var longTrait = parseNode.Value.IndexOf('l') >= 0;
			var unsignedTrait = parseNode.Value.IndexOf('u') >= 0;
			var decimalTrait = parseNode.Value.IndexOf('m') >= 0;

			var value = parseNode.Value.TrimEnd('f', 'F', 'd', 'd', 'l', 'L', 'u', 'U', 'm', 'M');

			if (decimalTrait)
			{
				syntaxNode[Constants.TYPE_ATTRIBUTE] = typeof(decimal).FullName;
				if (!decimal.TryParse(value, NumberStyles.Float, Constants.DefaultFormatProvider, out var decimalValue))
					throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_DECIMALCONSTANTOUTOFRANGE, parseNode.Value), parseNode);

				// decimal parsing doesn't accept exponent by default
				if (value.IndexOf('e') >= 0)
					value = decimalValue.ToString(Constants.DefaultFormatProvider);
			}
			else if (floatTrait)
				syntaxNode[Constants.TYPE_ATTRIBUTE] = typeof(float).FullName;
			else if (doubleTrait)
				syntaxNode[Constants.TYPE_ATTRIBUTE] = typeof(double).FullName;
			else
			{
				if (!ulong.TryParse(value, NumberStyles.None, Constants.DefaultFormatProvider, out var integer))
					throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_INTEGRALCONSTANTTOOLARGE, parseNode.Value), parseNode);

				syntaxNode[Constants.TYPE_ATTRIBUTE] = GetIntegralTypeName(integer, unsignedTrait, longTrait);
				value = integer.ToString(Constants.DefaultFormatProvider);
			}

			syntaxNode[Constants.VALUE_ATTRIBUTE] = value;
		}
		private static void ToHexNumberNode(ParseTreeNode parseNode, Dictionary<string, object> syntaxNode)
		{
			var hexDigits = parseNode.Value.Substring(2).TrimEnd('l', 'u');
			var suffix = parseNode.Value.Substring(2 + hexDigits.Length);

			if (!ulong.TryParse(hexDigits, NumberStyles.AllowHexSpecifier, Constants.DefaultFormatProvider, out var integer))
				throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_INTEGRALCONSTANTTOOLARGE, parseNode.Value), parseNode);

			syntaxNode[Constants.TYPE_ATTRIBUTE] = GetIntegralTypeName(integer, suffix.IndexOf('u') >= 0, suffix.IndexOf('l') >= 0);
			syntaxNode[Constants.VALUE_ATTRIBUTE] = integer.ToString(Constants.DefaultFormatProvider);
		}
		private static void ToBinaryNumberNode(ParseTreeNode parseNode, Dictionary<string, object> syntaxNode)
		{
			var binaryDigits = parseNode.Value.Substring(2).TrimEnd('l', 'u');
			var suffix = parseNode.Value.Substring(2 + binaryDigits.Length);

			var integer = 0UL;
			foreach (var digit in binaryDigits)
			{
				if (integer > ulong.MaxValue >> 1)
					throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_INTEGRALCONSTANTTOOLARGE, parseNode.Value), parseNode);

				integer = (integer << 1) | (digit == '1' ? 1UL : 0UL);
			}

			syntaxNode[Constants.TYPE_ATTRIBUTE] = GetIntegralTypeName(integer, suffix.IndexOf('u') >= 0, suffix.IndexOf('l') >= 0);
			syntaxNode[Constants.VALUE_ATTRIBUTE] = integer.ToString(Constants.DefaultFormatProvider);
		}
		/// <summary>
		///     C# spec: literals '2147483648' and '9223372036854775808' right after unary minus are 'int' and 'long'.
		/// </summary>
		private static bool IsMinValueLiteral(ParseTreeNode parseNode)
		{
			return parseNode.Type == TokenType.Number &&
				(parseNode.Value == "2147483648" || parseNode.Value == "9223372036854775808" || parseNode.Value == "9223372036854775808l");
		}
		private static void ToMinValueNode(ParseTreeNode parseNode, Dictionary<string, object> syntaxNode)
		{
			syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = Constants.EXPRESSION_TYPE_CONSTANT;
			syntaxNode[Constants.TYPE_ATTRIBUTE] = (parseNode.Value == "2147483648" ? typeof(int) : typeof(long)).FullName;
			syntaxNode[Constants.VALUE_ATTRIBUTE] = "-" + parseNode.Value.TrimEnd('l');
		}
		private static string GetIntegralTypeName(ulong value, bool unsignedTrait, bool longTrait)
		{
			// C# spec: type of integer literal is the first of these types in which its value can be represented
			if (unsignedTrait && longTrait)
				return typeof(ulong).FullName;
			if (unsignedTrait)
				return value <= uint.MaxValue ? typeof(uint).FullName : typeof(ulong).FullName;
			if (longTrait)
				return value <= long.MaxValue ? typeof(long).FullName : typeof(ulong).FullName;

			if (value <= int.MaxValue)
				return typeof(int).FullName;
			if (value <= uint.MaxValue)
				return typeof(uint).FullName;
			if (value <= long.MaxValue)
				return typeof(long).FullName;

			return typeof(ulong).FullName;
		}
		private static void ToIdentifierNode(ParseTreeNode parseNode, Dictionary<string, object> syntaxNode)
		{
			if (parseNode.Count == 0 &&
				(parseNode.Value == Constants.VALUE_TRUE_STRING ||
					parseNode.Value == Constants.VALUE_FALSE_STRING ||
					parseNode.Value == Constants.VALUE_NULL_STRING))
			{
				syntaxNode[Constants.EXPRESSION_TYPE_ATTRIBUTE] = ExpressionTypeByToken[(int)TokenType.Literal]; // constant
				syntaxNode[Constants.TYPE_ATTRIBUTE] = parseNode.Value == Constants.VALUE_NULL_STRING ? typeof(object).FullName : typeof(bool).FullName;
				syntaxNode[Constants.VALUE_ATTRIBUTE] = parseNode.Value == Constants.VALUE_TRUE_STRING ? Constants.TrueObject :
					parseNode.Value == Constants.VALUE_FALSE_STRING ? Constants.FalseObject : null;
			}

			syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = null;
			if (parseNode.Count > 0) syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareTypeArguments(parseNode, 0);

			syntaxNode[Constants.NAME_ATTRIBUTE] = parseNode.Value;
		}
		private static void ToResolveNode(ParseTreeNode parseNode, bool checkedScope, Dictionary<string, object> syntaxNode)
		{
			CheckNode(parseNode, 2, TokenType.None, TokenType.Identifier);
			syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = parseNode[0].ToSyntaxTree(checkedScope);
			syntaxNode[Constants.NAME_ATTRIBUTE] = parseNode[1].Value;
			if (parseNode[1].Count > 0) syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareTypeArguments(parseNode[1], 0);

			syntaxNode[Constants.USE_NULL_PROPAGATION_ATTRIBUTE] = parseNode.Type == TokenType.NullResolve ? Constants.TrueObject : Constants.FalseObject;
		}
		private static object ToTypeName(ParseTreeNode parseNode, TypeNameOptions options)
		{
			var allowShortName = (options & TypeNameOptions.ShortNames) != 0;
			var allowAliases = (options & TypeNameOptions.Aliases) != 0;
			var allowArrays = (options & TypeNameOptions.Arrays) != 0;
			if (parseNode.Type == TokenType.Identifier && parseNode.Count == 0 && allowShortName)
			{
				if (allowAliases && CSharpTypeNameAlias.TryGetTypeName(parseNode.Value, out var typeName))
					return typeName;

				return parseNode.Value;
			}

			if (parseNode.Type == TokenType.Call && parseNode.Count == 2 && parseNode.Value == "[" && parseNode[1].Count == 0 && allowArrays)
			{
				var arrayNode = new ParseTreeNode(parseNode.Token, TokenType.Identifier, nameof(Array));
				var argumentsNode = new ParseTreeNode(parseNode.Token, TokenType.Arguments, "<")
				{
					parseNode[0]
				};
				arrayNode.Add(argumentsNode);
				return ToTypeName(arrayNode, TypeNameOptions.None);
			}

			var syntaxNode = new Dictionary<string, object> {
				{ Constants.EXPRESSION_POSITION, parseNode.Token.Position },
				{ Constants.EXPRESSION_TYPE_ATTRIBUTE, Constants.EXPRESSION_TYPE_MEMBER_RESOLVE }
			};

			if (parseNode.Type == TokenType.Resolve)
			{
				CheckNode(parseNode, 2, TokenType.None, TokenType.Identifier);
				syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = ToTypeName(parseNode[0], TypeNameOptions.None);
				syntaxNode[Constants.NAME_ATTRIBUTE] = parseNode[1].Value;
				if (parseNode[1].Count > 0) syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareTypeArguments(parseNode[1], 0);

				syntaxNode[Constants.USE_NULL_PROPAGATION_ATTRIBUTE] = Constants.FalseObject;
			}
			else if (parseNode.Type == TokenType.Identifier)
			{
				var typeName = parseNode.Value;
				if (allowAliases && !CSharpTypeNameAlias.TryGetTypeName(parseNode.Value, out typeName))
					typeName = parseNode.Value;

				syntaxNode[Constants.EXPRESSION_ATTRIBUTE] = null;
				syntaxNode[Constants.NAME_ATTRIBUTE] = typeName;
				syntaxNode[Constants.USE_NULL_PROPAGATION_ATTRIBUTE] = Constants.FalseObject;
				if (parseNode.Count > 0) syntaxNode[Constants.ARGUMENTS_ATTRIBUTE] = PrepareTypeArguments(parseNode, 0);
			}
			else
				throw new ExpressionParserException(Resources.EXCEPTION_PARSER_TYPENAMEEXPECTED, parseNode);

			return new SyntaxTreeNode(syntaxNode);
		}

		private static Dictionary<string, object> PrepareArguments(ParseTreeNode parseNode, int argumentChildIndex, bool checkedScope)
		{
			var args = default(Dictionary<string, object>);
			if (argumentChildIndex >= parseNode.Count || parseNode[argumentChildIndex].Count == 0)
				return null;

			var argIdx = 0;
			var argumentsNode = parseNode[argumentChildIndex];
			args = new Dictionary<string, object>(argumentsNode.Count);
			foreach (var argNode in argumentsNode)
			{
				if (argNode.Type == TokenType.Colon)
				{
					CheckNode(argNode, 2, TokenType.Identifier);

					var argName = argNode[0].Value;
					args[argName] = argNode[1].ToSyntaxTree(checkedScope);
				}
				else
				{
					var argName = Constants.GetIndexAsString(argIdx++);
					args[argName] = argNode.ToSyntaxTree(checkedScope);
				}
			}

			return args;
		}
		private static Dictionary<string, object> PrepareTypeArguments(ParseTreeNode parseNode, int argumentChildIndex)
		{
			var args = default(Dictionary<string, object>);
			if (argumentChildIndex >= parseNode.Count || parseNode[argumentChildIndex].Count == 0)
				return null;

			var argIdx = 0;
			var argumentsNode = parseNode[argumentChildIndex];
			args = new Dictionary<string, object>(argumentsNode.Count);
			foreach (var argNode in argumentsNode)
			{
				var argName = Constants.GetIndexAsString(argIdx++);
				args[argName] = ToTypeName(argNode, TypeNameOptions.Aliases | TypeNameOptions.Arrays);
			}

			return args;
		}
		private static void CheckNode(ParseTreeNode parseNode, int childCount, TokenType childType0 = 0, TokenType childType1 = 0, TokenType childType2 = 0)
		{
			// ReSharper disable HeapView.BoxingAllocation
			if (parseNode.Count < childCount)
			{
				throw new ExpressionParserException(
					string.Format(Resources.EXCEPTION_PARSER_INVALIDCHILDCOUNTOFNODE, parseNode.Type, parseNode.Count, childCount), parseNode);
			}

			for (int i = 0, ct = Math.Min(3, childCount); i < ct; i++)
			{
				var childNode = parseNode[i];
				var childNodeType = parseNode[i].Type;
				if (i == 0 && childType0 != TokenType.None && childType0 != childNodeType)
				{
					throw new ExpressionParserException(
						string.Format(Resources.EXCEPTION_PARSER_INVALIDCHILDTYPESOFNODE, parseNode.Type, childNodeType, childType0), childNode);
				}

				if (i == 1 && childType1 != TokenType.None && childType1 != childNodeType)
				{
					throw new ExpressionParserException(
						string.Format(Resources.EXCEPTION_PARSER_INVALIDCHILDTYPESOFNODE, parseNode.Type, childNodeType, childType1), childNode);
				}

				if (i == 2 && childType2 != TokenType.None && childType2 != childNodeType)
				{
					throw new ExpressionParserException(
						string.Format(Resources.EXCEPTION_PARSER_INVALIDCHILDTYPESOFNODE, parseNode.Type, childNodeType, childType2), childNode);
				}
			}

			// ReSharper restore HeapView.BoxingAllocation
		}
		private static object UnescapeAndUnquote(string value, Token token)
		{
			if (value == null) return null;

			try
			{
				return StringUtils.UnescapeAndUnquote(value);
			}
			catch (InvalidOperationException e)
			{
				throw new ExpressionParserException(e.Message, e, token);
			}
		}
	}
}
