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
using System.Diagnostics;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	internal static class BinaryBinder
	{
		private static readonly Func<object, object, string> StringConcat = string.Concat;

		public static bool TryBind
			(SyntaxTreeNode node, BindingContext bindingContext, TypeDescription expectedType, out Expression boundExpression, out Exception bindingError)
		{
			if (node == null) throw new ArgumentNullException(nameof(node));
			if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));
			if (expectedType == null) throw new ArgumentNullException(nameof(expectedType));

			boundExpression = null;
			bindingError = null;

			var expressionType = node.GetExpressionType(true);
			var left = node.GetLeftExpression(true);
			var right = node.GetRightExpression(true);
			var methodName = node.GetMethodName(false);
			var conversion = node.GetConversion(false);
			var conversionLambda = default(Expression);
			var methodMember = default(MemberDescription);

			if (!AnyBinder.TryBindInNewScope(left, bindingContext, TypeDescription.ObjectType, out var leftOperand, out bindingError))
				return false;
			if (!AnyBinder.TryBindInNewScope(right, bindingContext, TypeDescription.ObjectType, out var rightOperand, out bindingError))
				return false;

			if (methodName != null) bindingContext.TryResolveMember(methodName, out methodMember);

			if (conversion != null)
			{
				AnyBinder.TryBindInNewScope(conversion, bindingContext, TypeDescription.ObjectType, out conversionLambda, out bindingError);
				bindingError = null;
			}

			Debug.Assert(leftOperand != null, "leftOperand != null");
			Debug.Assert(rightOperand != null, "rightOperand != null");

			switch (expressionType)
			{
				case Constants.EXPRESSION_TYPE_ADD:
					if (leftOperand.Type == typeof(string) || rightOperand.Type == typeof(string))
					{
						boundExpression = Expression.Call
						(
							StringConcat.GetMethodInfo(),
							Expression.Convert(leftOperand, typeof(object)),
							Expression.Convert(rightOperand, typeof(object))
						);
						break;
					}

					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Add, out boundExpression))
						boundExpression = Expression.Add(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_ADD_CHECKED:
					if (leftOperand.Type == typeof(string) || rightOperand.Type == typeof(string))
					{
						boundExpression = Expression.Call
						(
							StringConcat.GetMethodInfo(),
							Expression.Convert(leftOperand, typeof(object)),
							Expression.Convert(rightOperand, typeof(object))
						);
						break;
					}

					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.AddChecked, out boundExpression))
						boundExpression = Expression.AddChecked(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_SUBTRACT:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Subtract, out boundExpression))
						boundExpression = Expression.Subtract(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_SUBTRACT_CHECKED:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.SubtractChecked, out boundExpression))
						boundExpression = Expression.SubtractChecked(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_LEFT_SHIFT:
					ExpressionUtils.TryPromoteUnaryOperation(ref leftOperand, ExpressionType.LeftShift, out boundExpression);
					ExpressionUtils.TryPromoteUnaryOperation(ref rightOperand, ExpressionType.LeftShift, out boundExpression);
					boundExpression = Expression.LeftShift(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_RIGHT_SHIFT:
					ExpressionUtils.TryPromoteUnaryOperation(ref leftOperand, ExpressionType.RightShift, out boundExpression);
					ExpressionUtils.TryPromoteUnaryOperation(ref rightOperand, ExpressionType.RightShift, out boundExpression);
					boundExpression = Expression.RightShift(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_GREATER_THAN:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.GreaterThan, out boundExpression))
						boundExpression = Expression.GreaterThan(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_GREATER_THAN_OR_EQUAL:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.GreaterThanOrEqual, out boundExpression))
						boundExpression = Expression.GreaterThanOrEqual(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_LESS_THAN:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.LessThan, out boundExpression))
						boundExpression = Expression.LessThan(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_LESS_THAN_OR_EQUAL:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.LessThanOrEqual, out boundExpression))
						boundExpression = Expression.LessThanOrEqual(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_POWER:
					// numbers are always raised to a power as double: 2 ** -1 = 0.5
					if (!TryPromoteToDouble(ref leftOperand, ref rightOperand) &&
						ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Power, out boundExpression))
						break;

					TryPromoteToDouble(ref leftOperand, ref rightOperand); // 'null' operand is replaced with typed one by promotion
					boundExpression = Expression.Power(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_DIVIDE:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Divide, out boundExpression))
						boundExpression = Expression.Divide(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_MULTIPLY:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Multiply, out boundExpression))
						boundExpression = Expression.Multiply(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_MULTIPLY_CHECKED:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.MultiplyChecked, out boundExpression))
						boundExpression = Expression.MultiplyChecked(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_MODULO:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Modulo, out boundExpression))
						boundExpression = Expression.Modulo(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_EQUAL:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Equal, out boundExpression))
						boundExpression = Expression.Equal(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_NOT_EQUAL:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.NotEqual, out boundExpression))
						boundExpression = Expression.NotEqual(leftOperand, rightOperand);
					break;
				case Constants.EXPRESSION_TYPE_AND:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.And, out boundExpression))
						boundExpression = Expression.And(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_OR:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Or, out boundExpression))
						boundExpression = Expression.Or(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_EXCLUSIVE_OR:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.ExclusiveOr, out boundExpression))
						boundExpression = Expression.ExclusiveOr(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_AND_ALSO:
					boundExpression = Expression.AndAlso(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_OR_ELSE:
					boundExpression = Expression.OrElse(leftOperand, rightOperand, methodMember);
					break;
				case Constants.EXPRESSION_TYPE_COALESCE:
					if (!ExpressionUtils.TryPromoteBinaryOperation(ref leftOperand, ref rightOperand, ExpressionType.Coalesce, out boundExpression))
						boundExpression = Expression.Coalesce(leftOperand, rightOperand, conversionLambda as LambdaExpression);
					break;

				default:
					bindingError = new ExpressionParserException(string.Format(Resources.EXCEPTION_BIND_UNKNOWNEXPRTYPE, expressionType), node);
					return false;
			}

			return ConstantEvaluator.TryCheckOverflow(node, bindingContext, ref boundExpression, ref bindingError);
		}

		private static bool TryPromoteToDouble(ref Expression leftOperand, ref Expression rightOperand)
		{
			var leftType = TypeDescription.GetTypeDescription(leftOperand.Type);
			var rightType = TypeDescription.GetTypeDescription(rightOperand.Type);
			if (!(leftType.IsNullable ? leftType.UnderlyingType : leftType).IsNumber || !(rightType.IsNullable ? rightType.UnderlyingType : rightType).IsNumber)
				return false;

			var operandType = leftType.IsNullable || rightType.IsNullable ? typeof(double?) : typeof(double);
			if (leftOperand.Type != operandType) leftOperand = Expression.Convert(leftOperand, operandType);
			if (rightOperand.Type != operandType) rightOperand = Expression.Convert(rightOperand, operandType);
			return true;
		}
	}
}
