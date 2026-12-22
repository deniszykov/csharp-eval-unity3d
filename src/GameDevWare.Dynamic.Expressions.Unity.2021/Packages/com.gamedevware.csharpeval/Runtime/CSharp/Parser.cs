/*
	Copyright (c) 2016 Denis Zykov, GameDevWare.com

	This a part of "C# Eval()" Unity Asset - https://www.assetstore.unity3d.com/en/#!/content/56706

	THIS SOFTWARE IS DISTRIBUTED "AS-IS" WITHOUT ANY WARRANTIES, CONDITIONS AND
	REPRESENTATIONS WHETHER EXPRESS OR IMPLIED, INCLUDING WITHOUT LIMITATION THE
	IMPLIED WARRANTIES AND CONDITIONS OF MERCHANTABILITY, MERCHANTABLE QUALITY,
	FITNESS FOR A PARTICULAR PURPOSE, DURABILITY, NON-INFRINGEMENT, PERFORMANCE
	AND THOSE ARISING BY STATUTE OR FROM CUSTOM OR USAGE OF TRADE OR COURSE OF DEALING.

	This source code is distributed via Unity Asset Store,
	to use it in your project you should accept Terms of Service and EULA
	https://unity3d.com/ru/legal/as_terms
*/

using System;
using System.Collections.Generic;
using System.Linq;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.CSharp
{
	/// <summary>
	///     Expression parser. Converts stream of <see cref="Token" /> to parser tree(<see cref="ParseTreeNode" />).
	/// </summary>
	public class Parser
	{
		private static readonly TokenType[] CommonTerm = { TokenType.Comma, TokenType.RightParentheses, TokenType.RightBracket, TokenType.RightCurlyBracket };
		private static readonly TokenType[] ConditionTerm = { TokenType.Colon };
		private static readonly TokenType[] GeneticArgumentsTerm = { TokenType.Comma, TokenType.GreaterThan, TokenType.RightShift };
		private static readonly TokenType[] NewTerm = { TokenType.Call, TokenType.LeftCurlyBracket };
		private static readonly TokenType[] NullableTerm = { TokenType.Comma, TokenType.RightParentheses, TokenType.GreaterThan, TokenType.RightShift };
		private static readonly Dictionary<int, int> TokenPrecedence;
		private static readonly Dictionary<int, int> UnaryReplacement;
		// limits recursion in parser and later in syntax tree builder/binder to prevent StackOverflowException on deeply nested expressions
		private const int MAX_EXPRESSION_DEPTH = 256;

		private readonly Stack<ParseTreeNode> stack;

		private readonly List<Token> tokens;
		private int depth;

		static Parser()
		{
			UnaryReplacement = new Dictionary<int, int> {
				{ (int)TokenType.Add, (int)TokenType.Plus },
				{ (int)TokenType.Subtract, (int)TokenType.Minus }
			};
			TokenPrecedence = new Dictionary<int, int>();
			var tokenPrecedenceList = new[] {
				// Primary
				new[] { TokenType.Resolve, TokenType.NullResolve, TokenType.Call, TokenType.Typeof, TokenType.Default },

				// New
				new[] { TokenType.New },

				// Unary
				new[] { TokenType.Plus, TokenType.Minus, TokenType.Not, TokenType.Complement, TokenType.Convert },

				// Power (not in C#, binds tighter than multiplicative like in other languages)
				new[] { TokenType.Power },

				// Multiplicative
				new[] { TokenType.Division, TokenType.Multiplication, TokenType.Modulo },

				// Additive
				new[] { TokenType.Add, TokenType.Subtract },

				// Shift
				new[] { TokenType.LeftShift, TokenType.RightShift },

				// Relational and type testing
				new[] { TokenType.GreaterThan, TokenType.GreaterThanOrEquals, TokenType.LesserThan, TokenType.LesserThanOrEquals, TokenType.Is, TokenType.As },

				// Equality
				new[] { TokenType.EqualsTo, TokenType.NotEqualsTo },

				// Logical AND
				new[] { TokenType.And },

				// Logical XOR
				new[] { TokenType.Xor },

				// Logical OR
				new[] { TokenType.Or },

				// Conditional AND
				new[] { TokenType.AndAlso },

				// Conditional OR
				new[] { TokenType.OrElse },

				// Null-coalescing
				new[] { TokenType.Coalesce },

				// Conditional
				new[] { TokenType.Conditional },

				// Other
				new[] { TokenType.Colon, TokenType.Assignment, TokenType.Lambda }
			};
			for (var i = 0; i < tokenPrecedenceList.Length; i++)
			{
				var tokenList = tokenPrecedenceList[i];
				foreach (var token in tokenList)
				{
					TokenPrecedence.Add((int)token, i);
				}
			}
		}
		private Parser(IEnumerable<Token> tokens)
		{
			if (tokens == null) throw new ArgumentNullException(nameof(tokens));

			this.tokens = new List<Token>(tokens as List<Token> ?? new List<Token>(tokens));
			this.stack = new Stack<ParseTreeNode>();
		}
		/// <summary>
		///     Converts stream of <see cref="Token" /> to parser tree(<see cref="ParseTreeNode" />).
		/// </summary>
		/// <param name="tokens">Stream of <see cref="Token" />.</param>
		/// <returns>A parser tree(<see cref="ParseTreeNode" /></returns>
		public static ParseTreeNode Parse(IEnumerable<Token> tokens)
		{
			if (tokens == null) throw new ArgumentNullException(nameof(tokens));

			var parser = new Parser(tokens);
			parser.Expression();
			if (parser.stack.Count == 0)
				throw new ExpressionParserException(Resources.EXCEPTION_PARSER_EXPRESSIONISEMPTY, null);

			if (parser.stack.Count > 1)
				throw new ExpressionParserException(Resources.EXCEPTION_PARSER_MISSING_OPERATOR, parser.stack.First());

			return parser.stack.Pop();
		}

		private bool Expression(TokenType @operator = default, TokenType[] terminator = null)
		{
			if (this.depth >= MAX_EXPRESSION_DEPTH)
			{
				var nextToken = this.tokens.Count > 0 ? this.tokens[0] : default;
				throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_EXPRESSIONTOODEEP, MAX_EXPRESSION_DEPTH), nextToken);
			}

			// parser instance is not reused after exception, so no need to restore depth in 'finally'
			this.depth++;
			var changed = this.ExpressionCore(@operator, terminator);
			this.depth--;
			return changed;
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
		private bool ExpressionCore(TokenType @operator, TokenType[] terminator)
		{
			var iterations = 0;
			var changed = false;
			while (this.tokens.Count > 0)
			{
				var token = this.DequeueToken();
				try
				{
					if (iterations == 0 && UnaryReplacement.ContainsKey((int)token.Type))
						token = token.ChangeType((TokenType)UnaryReplacement[(int)token.Type]);

					if ((token.Type == TokenType.LeftParentheses && iterations > 0) || token.Type == TokenType.LeftBracket || token.Type == TokenType.NullIndex)
					{
						var callToken = token.ChangeType(TokenType.Call);
						token = token.ChangeType(TokenType.Arguments);

						this.tokens.Insert(0, token);
						this.tokens.Insert(0, callToken);
						continue;
					}

					if (terminator != null && Array.IndexOf(terminator, token.Type) >= 0)
					{
						this.tokens.Insert(0, token);
						break;
					}

					var node = new ParseTreeNode(token);

					// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
					switch (token.Type)
					{
						case TokenType.Identifier:
						case TokenType.Literal:
						case TokenType.Number:
							this.stack.Push(node);
							changed = true;
							break;
						case TokenType.Complement:
						case TokenType.Not:
						case TokenType.Plus:
						case TokenType.Convert:
						case TokenType.Minus:
							this.stack.Push(node);
							if (!this.Expression(node.Type, terminator))
								throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_OPREQUIRESOPERAND, token.Type), token);

							this.CombineUnary(node.Token);
							changed = true;
							break;
						case TokenType.New:
							this.stack.Push(node);
							if (!this.Expression(node.Type, UnionTerminators(terminator, NewTerm)))
								throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_OPREQUIRESOPERAND, token.Type), token);

							// 'new T?[' is always an array of nullable type
							if (this.PeekNextTokenType() == TokenType.Call && this.tokens[0].Value == "?[")
							{
								var callToken = this.DequeueToken();
								if (!this.TryMakeNullableArrayType(callToken))
									this.tokens.Insert(0, callToken);
							}

							this.CombineUnary(node.Token); // collect Type for 'NEW'

							// parse constructor call
							var haveConstructor = false;
							if (this.PeekNextTokenType() == TokenType.Call)
							{
								haveConstructor = true;

								this.CheckAndConsumeToken(TokenType.Call);
								var constructorNode = new ParseTreeNode(this.DequeueToken());
								this.stack.Push(constructorNode); // push 'ARGUMENTS' into stack

								while (this.Expression(constructorNode.Type, CommonTerm))
								{
									this.CombineUnary(constructorNode.Token); // push 'ARGUMENTS'
									if (this.tokens.Count == 0 || this.PeekNextTokenType() != TokenType.Comma)
										break;

									this.CheckAndConsumeToken(TokenType.Comma);
								}

								this.CheckAndConsumeClosingToken(constructorNode.Token);
								this.CombineUnary(constructorNode.Token); // collect Arguments for 'NEW'
							}

							// parse initializer
							if (this.PeekNextTokenType() == TokenType.LeftCurlyBracket)
							{
								if (!haveConstructor)
								{
									// push empty constructor into 'NEW' node
									var constructorNode = new ParseTreeNode(token, TokenType.Arguments);
									this.stack.Push(constructorNode); // push 'ARGUMENTS' into stack
									this.CombineUnary(constructorNode.Token); // collect Arguments for 'NEW'
								}

								var initializerNode = new ParseTreeNode(this.DequeueToken(), TokenType.Initializers);

								this.stack.Push(initializerNode.WithOtherType(TokenType.MemberOrListInit)); // push 'INIT' into stack
								this.stack.Push(initializerNode); // push 'INITIALIZERS' into stack

								while (this.Expression(initializerNode.Type, CommonTerm))
								{
									this.CombineUnary(initializerNode.Token); // push 'INITIALIZERS'
									if (this.tokens.Count == 0 || this.PeekNextTokenType() != TokenType.Comma)
										break;

									this.CheckAndConsumeToken(TokenType.Comma);
								}

								this.CheckAndConsumeToken(TokenType.RightCurlyBracket);
								this.CombineBinary(initializerNode.Token);
							}

							changed = true;
							break;
						case TokenType.Add:
						case TokenType.Subtract:
						case TokenType.Division:
						case TokenType.Multiplication:
						case TokenType.Power:
						case TokenType.Modulo:
						case TokenType.And:
						case TokenType.Or:
						case TokenType.Xor:
						case TokenType.LeftShift:
						case TokenType.RightShift:
						case TokenType.AndAlso:
						case TokenType.OrElse:
						case TokenType.GreaterThan:
						case TokenType.GreaterThanOrEquals:
						case TokenType.LesserThan:
						case TokenType.LesserThanOrEquals:
						case TokenType.EqualsTo:
						case TokenType.NotEqualsTo:
						case TokenType.Resolve:
						case TokenType.NullResolve:
						case TokenType.Coalesce:
						case TokenType.Colon:
						case TokenType.Assignment:
						case TokenType.Comma:
						case TokenType.Is:
						case TokenType.As:
						case TokenType.Call:
						case TokenType.Lambda:
							if (token.Type == TokenType.LesserThan && this.TryMakeGenericArguments(token))
							{
								changed = true;
								continue;
							}

							if (token.Type == TokenType.Assignment && @operator != TokenType.Initializers)
								goto default; // unexpected '=' token

							if (@operator != TokenType.None && this.ComputePrecedence(node.Type, @operator) <= 0 &&
								!IsRightAssociative(node.Type, @operator))
							{
								this.tokens.Insert(0, token);
								return changed;
							}

							// 'T?[]' is a type name because index can't be empty
							if (token.Type == TokenType.Call && token.Value == "?[" &&
								this.tokens.Count > 1 && this.tokens[1].Type == TokenType.RightBracket &&
								this.TryMakeNullableArrayType(token))
							{
								changed = true;
								continue;
							}

							this.stack.Push(node);
							if (!this.Expression(node.Type, terminator))
								throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_OPREQUIRESSECONDOPERAND, token.Type), token);

							this.CombineBinary(node.Token);

							if (token.Type == TokenType.Call &&
								node.Count == 2 &&
								node[0].Type == TokenType.Identifier &&
								(
									string.Equals(node[0].Value, "unchecked", StringComparison.Ordinal) ||
									string.Equals(node[0].Value, "checked", StringComparison.Ordinal) ||
									string.Equals(node[0].Value, "typeof", StringComparison.Ordinal) ||
									string.Equals(node[0].Value, "default", StringComparison.Ordinal)
								) &&
								node[1].Count == 1)
							{
								var newType = string.Equals(node[0].Value, "unchecked", StringComparison.Ordinal) ? TokenType.UncheckedScope :
									string.Equals(node[0].Value, "checked", StringComparison.Ordinal) ? TokenType.CheckedScope :
									string.Equals(node[0].Value, "typeof", StringComparison.Ordinal) ? TokenType.Typeof :
									string.Equals(node[0].Value, "default", StringComparison.Ordinal) ? TokenType.Default :
									TokenType.Call;

								var newNode = node[1].WithOtherType(newType);

								this.stack.Pop();
								this.stack.Push(newNode);
							}
							else if (token.Type == TokenType.Lambda)
							{
								var lambda = this.stack.Pop();
								var lambdaArguments = lambda[0];

								// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
								switch (lambdaArguments.Type)
								{
									case TokenType.Identifier:
										var newArguments = new ParseTreeNode(lambdaArguments.Token, TokenType.Arguments, "(")
										{
											lambdaArguments
										};
										lambda.Replace(0, newArguments);
										break;
									case TokenType.Convert:
									case TokenType.Group:
										var convertedArguments = lambdaArguments.WithOtherType(TokenType.Arguments);
										lambda.Replace(0, convertedArguments);
										break;
									default:
										throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKEN, token), token);
								}

								this.stack.Push(lambda);
							}

							changed = true;
							break;
						case TokenType.Conditional:
							if (@operator != TokenType.None && this.ComputePrecedence(node.Type, @operator) <= 0)
							{
								this.tokens.Insert(0, token);
								return changed;
							}

							if (this.TryMakeNullableType(token))
							{
								changed = true;
								continue;
							}

							this.stack.Push(node);
							var colonIdx = this.FindConditionClosingToken();
							if (colonIdx < 0)
								throw new ExpressionParserException(Resources.EXCEPTION_PARSER_COLONISEXPRECTED, token);

							this.Expression(terminator: ConditionTerm);
							this.CheckAndConsumeToken(TokenType.Colon, TokenType.Assignment);
							this.Expression(terminator: UnionTerminators(CommonTerm, terminator).ToArray());
							this.CombineTernary(node.Token);
							changed = true;
							break;
						case TokenType.NullIndex:
						case TokenType.LeftBracket:
						case TokenType.LeftParentheses:
						case TokenType.LeftCurlyBracket:
						case TokenType.Arguments:
							if (token.Type == TokenType.LeftParentheses)
								node = node.WithOtherType(TokenType.Group);

							if (token.Type == TokenType.LeftCurlyBracket && (@operator == TokenType.Initializers || @operator == TokenType.Assignment))
								node = node.WithOtherType(TokenType.Initializers);
							else if (token.Type == TokenType.LeftCurlyBracket)
								goto default; // unexpected '{' token

							this.stack.Push(node);
							while (this.Expression(node.Type, CommonTerm))
							{
								this.CombineUnary(node.Token);
								if (this.tokens.Count == 0 || this.PeekNextTokenType() != TokenType.Comma)
									break;

								this.CheckAndConsumeToken(TokenType.Comma);
							}

							this.CheckAndConsumeClosingToken(token);

							if (token.Type == TokenType.LeftParentheses &&
								iterations == 0 &&
								node.Count == 1 &&
								IsTypeName(node[0]) &&
								(IsTypeOnlyName(node[0]) || this.IsCastFollower()))
							{
								// conversion operation
								if (this.Expression(TokenType.Convert, terminator) && this.stack.Any(n => ReferenceEquals(n, node)))
								{
									this.CombineUnary(node.Token);
									this.stack.Pop();
									this.stack.Push(node.WithOtherType(TokenType.Convert));
								}
							}

							changed = true;
							break;
						default:
							throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKEN, token), token);
					}

					iterations++;
				}
				// filter instead of catch-and-rethrow: nested rethrows on every recursion level consume a lot of stack
				catch (Exception exception) when (IsWrappableException(exception))
				{
					throw new ExpressionParserException(exception.Message, exception, token);
				}
			}

			return changed;
		}

		private bool TryMakeGenericArguments(Token currentToken)
		{
			if (this.stack.Count == 0 || this.stack.Peek().Type != TokenType.Identifier)
				return false;

			var closingTokenIndex = this.FindGenericArgClosingToken();
			if (closingTokenIndex < 0)
				return false;

			var argumentsNode = new ParseTreeNode(currentToken, TokenType.Arguments, currentToken.Value);
			this.stack.Push(argumentsNode);

			var closingToken = default(Token);
			do
			{
				var argumentAdded = false;

				while (this.Expression(argumentsNode.Type, GeneticArgumentsTerm))
				{
					argumentAdded = true;

					// put argument into 'Arguments' node
					this.CombineUnary(currentToken);

					if (this.tokens.Count == 0 || this.PeekNextTokenType() != TokenType.Comma)
						break;

					this.CheckAndConsumeToken(TokenType.Comma);
					argumentAdded = false;
				}

				closingToken = this.DequeueToken();
				if (closingToken.Type == TokenType.RightShift) // split '>>' into 2 '>' tokens
				{
					this.tokens.Insert(0,
						new Token(TokenType.GreaterThan, ">", closingToken.LineNumber, closingToken.ColumnNumber + 1, closingToken.TokenLength - 1));
				}
				else if (closingToken.Type != TokenType.Comma && closingToken.Type != TokenType.GreaterThan)
				{
					throw new ExpressionParserException(
						string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKENWHILEOTHEREXPECTED, TokenType.GreaterThan), closingToken);
				}

				if (argumentAdded)
					continue;

				// add 'None' as argument if empty argument is specified
				this.stack.Push(new ParseTreeNode(closingToken, TokenType.Identifier, string.Empty));
				this.CombineUnary(currentToken);
			} while (closingToken.Type != TokenType.GreaterThan && closingToken.Type != TokenType.RightShift);

			// put 'Arguments' into 'Identifier' node
			this.CombineUnary(currentToken);

			return true;
		}
		private bool TryMakeNullableType(Token currentToken)
		{
			if (this.stack.Count == 0)
				return false;

			// '.' or 'Identifier' should be at top of stack
			// and ')' '>' ',' token ahead
			var stackTop = this.stack.Peek();
			if ((stackTop.Type != TokenType.Identifier && stackTop.Type != TokenType.Resolve) ||
				(this.tokens.Count != 0 && Array.IndexOf(NullableTerm, this.PeekNextTokenType()) < 0))
				return false;

			this.MakeNullableType(currentToken);
			return true;
		}
		/// <summary>
		///     Splits '?[' into nullable mark of a type at top of stack and '[' of an array: 'T?[]', 'new T?[1]'.
		/// </summary>
		private bool TryMakeNullableArrayType(Token callToken)
		{
			if (this.stack.Count == 0 || (this.stack.Peek().Type != TokenType.Identifier && this.stack.Peek().Type != TokenType.Resolve))
				return false;

			var bracketToken = new Token(TokenType.Arguments, "[", callToken.LineNumber, callToken.ColumnNumber + 1, 1);
			this.tokens[0] = bracketToken; // 'Arguments' token always goes after 'Call'
			this.tokens.Insert(0, bracketToken.ChangeType(TokenType.Call));

			this.MakeNullableType(new Token(TokenType.Conditional, "?", callToken.LineNumber, callToken.ColumnNumber, 1));
			return true;
		}
		private void MakeNullableType(Token currentToken)
		{
			var identifier = this.stack.Pop();
			var argumentsNode = new ParseTreeNode(currentToken, TokenType.Arguments, "<");
			var nullableNode = new ParseTreeNode(currentToken, TokenType.Identifier, nameof(Nullable));

			argumentsNode.Add(identifier);
			nullableNode.Add(argumentsNode);

			this.stack.Push(nullableNode);
		}

		private int FindConditionClosingToken()
		{
			var lastTokenIdx = -1;
			var depth = 0;
			for (var i = 0; i < this.tokens.Count; i++)
			{
				// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
				switch (this.tokens[i].Type)
				{
					case TokenType.Colon:
						if (depth == 0)
							lastTokenIdx = i + 1;
						continue;
					case TokenType.LeftParentheses:
					case TokenType.LeftBracket:
					case TokenType.LeftCurlyBracket:
					case TokenType.NullIndex:
						depth++;
						continue;
					case TokenType.RightParentheses:
					case TokenType.RightBracket:
					case TokenType.RightCurlyBracket:
						depth--;
						continue;
					case TokenType.Comma:
						if (depth == 0)
							break;

						continue;
					default:
						continue;
				}

				break;
			}

			return lastTokenIdx;
		}
		private int FindGenericArgClosingToken()
		{
			const int NOT_FOUND = -1;

			var depth = 0;
			for (var i = 0; i < this.tokens.Count; i++)
			{
				// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
				switch (this.tokens[i].Type)
				{
					case TokenType.Identifier:
					case TokenType.Resolve:
					case TokenType.Comma:
					case TokenType.Conditional:
						continue;
					case TokenType.GreaterThan:
						depth--;
						if (depth < 0)
							return this.IsGenericArgFollower(i + 1) ? i : NOT_FOUND;

						break;
					case TokenType.RightShift:
						depth -= 2;
						if (depth == -1)
							return this.IsGenericArgFollower(i + 1) ? i : NOT_FOUND;
						if (depth < 0)
							return i; // second '>' closes enclosing generic arguments

						break;
					case TokenType.LesserThan:
						depth++;
						break;
					case TokenType.LeftBracket:
					case TokenType.NullIndex:
						// array type rank specifier '[]' or '?[]'
						if (i + 1 < this.tokens.Count && this.tokens[i + 1].Type == TokenType.RightBracket)
						{
							i++;
							continue;
						}

						return NOT_FOUND;
					default:
						return NOT_FOUND;
				}
			}

			return NOT_FOUND;
		}

		private bool IsGenericArgFollower(int index)
		{
			// like C# disambiguation rule: 'f(a < b, c > d)' is two comparisons, because 'd' can't follow a type name
			if (index >= this.tokens.Count)
				return true;

			// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
			switch (this.tokens[index].Type)
			{
				case TokenType.Identifier:
				case TokenType.Literal:
				case TokenType.Number:
				case TokenType.Add:
				case TokenType.Subtract:
				case TokenType.Plus:
				case TokenType.Minus:
				case TokenType.Not:
				case TokenType.Complement:
				case TokenType.New:
					return false;
				default:
					return true;
			}
		}

		private static bool IsTypeName(ParseTreeNode node)
		{
			// 'Identifier', 'Resolve' or array type 'T[]' which is parsed as 'Call' with empty '[' arguments
			while (node.Type == TokenType.Call && node.Count == 2 && node.Value == "[" && node[1].Count == 0)
				node = node[0];

			return node.Type == TokenType.Identifier || node.Type == TokenType.Resolve;
		}

		private static bool IsTypeOnlyName(ParseTreeNode node)
		{
			// C# spec: '(T)x' is a cast if 'T' is a type, but not an expression: 'int', 'int?', 'T[]'
			if (node.Type == TokenType.Identifier && node.Count == 0 && CSharpTypeNameAlias.TryGetTypeName(node.Value, out _))
				return true;
			if (node.Type == TokenType.Identifier && node.Token.Type == TokenType.Conditional) // 'T?' made by TryMakeNullableType
				return true;
			if (node.Type == TokenType.Call && node.Count == 2 && node.Value == "[" && node[1].Count == 0) // 'T[]'
				return true;

			return false;
		}
		private bool IsCastFollower()
		{
			// C# spec: '(x)y' is a cast if token after ')' is '~', '!', '(', identifier, literal or keyword
			// so '(x) - 1' and '(x) + 1' are binary operations
			// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
			switch (this.PeekNextTokenType())
			{
				case TokenType.Complement:
				case TokenType.Not:
				case TokenType.LeftParentheses:
				case TokenType.Identifier:
				case TokenType.Literal:
				case TokenType.Number:
				case TokenType.New:
					return true;
				default:
					return false;
			}
		}
		private void CheckAndConsumeToken(TokenType expectedType1, TokenType expectedType2 = 0, TokenType expectedType3 = 0)
		{
			var token = this.tokens.Count > 0 ? this.DequeueToken() : default;
			var actualType = token.Type;
			if (actualType == TokenType.None || (actualType != expectedType1 && actualType != expectedType2 && actualType != expectedType3))
			{
				var expectedTokens = expectedType1 +
					(expectedType2 != TokenType.None ? expectedType2.ToString() : string.Empty) +
					(expectedType3 != TokenType.None ? expectedType3.ToString() : string.Empty);
				throw new ExpressionParserException(string.Format(Resources.EXCEPTION_PARSER_UNEXPECTEDTOKENWHILEOTHEREXPECTED, expectedTokens), token);
			}
		}
		private void CheckAndConsumeClosingToken(Token openingToken)
		{
			// closing bracket should match opening one: '(' -> ')', '[' and '?[' -> ']', '{' -> '}'
			switch (openingToken.Value)
			{
				case "(":
					this.CheckAndConsumeToken(TokenType.RightParentheses);
					break;
				case "[":
				case "?[":
					this.CheckAndConsumeToken(TokenType.RightBracket);
					break;
				case "{":
					this.CheckAndConsumeToken(TokenType.RightCurlyBracket);
					break;
				default:
					this.CheckAndConsumeToken(TokenType.RightParentheses, TokenType.RightBracket, TokenType.RightCurlyBracket);
					break;
			}
		}
		private TokenType PeekNextTokenType()
		{
			var token = this.tokens.Count > 0 ? this.tokens[0] : default;
			return token.Type;
		}
		private void CombineUnary(Token operation)
		{
			if (this.stack.Count < 2) throw new ExpressionParserException(Resources.EXCEPTION_PARSER_UNARYOPREQOPERAND, operation);

			var operand = this.stack.Pop();
			var @operator = this.stack.Pop();

			@operator.Add(operand);
			this.stack.Push(@operator);
		}
		private void CombineBinary(Token operation)
		{
			if (this.stack.Count < 3) throw new ExpressionParserException(Resources.EXCEPTION_PARSER_BINARYOPREQOPERAND, operation);

			var rightOperand = this.stack.Pop();
			var @operator = this.stack.Pop();
			var leftOperand = this.stack.Pop();

			@operator.Add(leftOperand);
			@operator.Add(rightOperand);
			this.stack.Push(@operator);
		}
		private void CombineTernary(Token operation)
		{
			if (this.stack.Count < 4) throw new ExpressionParserException(Resources.EXCEPTION_PARSER_TERNARYOPREQOPERAND, operation);

			var rightOperand = this.stack.Pop();
			var leftOperand = this.stack.Pop();
			var @operator = this.stack.Pop();
			var baseOperand = this.stack.Pop();

			@operator.Add(baseOperand);
			@operator.Add(leftOperand);
			@operator.Add(rightOperand);

			this.stack.Push(@operator);
		}

		private static TokenType[] UnionTerminators(TokenType[] first, TokenType[] second)
		{
			if (first == null)
				return second;
			if (second == null)
				return first;

			if (ReferenceEquals(first, second))
				return first;

			// check if 'first' is subset of 'second'
			var firstMatches = 0;
			foreach (var item in second)
			{
				firstMatches += Array.IndexOf(first, item) >= 0 ? 1 : 0;
			}

			if (firstMatches == second.Length)
				return first; // 'second' is subset of 'first'

			// check if 'second' is subset of 'first'
			var secondMatches = 0;
			foreach (var item in first)
			{
				secondMatches += Array.IndexOf(second, item) >= 0 ? 1 : 0;
			}

			if (secondMatches == first.Length)
				return second; // 'second' is subset of 'first'

			// just combine them
			var newTerms = new TokenType[first.Length + second.Length];
			first.CopyTo(newTerms, 0);
			second.CopyTo(newTerms, first.Length);
			return newTerms;
		}

		private static bool IsRightAssociative(TokenType tokenType, TokenType enclosingOperator)
		{
			// 'x => y => x' is 'x => (y => x)', 'a ** b ** c' is 'a ** (b ** c)'
			return tokenType == enclosingOperator && (tokenType == TokenType.Lambda || tokenType == TokenType.Power);
		}

		private int ComputePrecedence(TokenType tokenType1, TokenType tokenType2)
		{
			if (!TokenPrecedence.TryGetValue((int)tokenType1, out var precedence1))
				precedence1 = int.MaxValue;

			if (!TokenPrecedence.TryGetValue((int)tokenType2, out var precedence2))
				precedence2 = int.MaxValue;

			return precedence2.CompareTo(precedence1);
		}

		private Token DequeueToken()
		{
			if (this.tokens.Count == 0) throw new InvalidOperationException(Resources.EXCEPTION_LIST_LISTISEMPTY);

			var first = this.tokens[0];
			this.tokens.RemoveAt(0);
			return first;
		}
	}
}
