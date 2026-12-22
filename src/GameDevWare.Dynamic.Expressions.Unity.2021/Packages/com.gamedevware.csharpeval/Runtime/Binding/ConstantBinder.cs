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
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	internal static class ConstantBinder
	{
		public static bool TryBind
			(SyntaxTreeNode node, BindingContext bindingContext, TypeDescription expectedType, out Expression boundExpression, out Exception bindingError)
		{
			if (node == null) throw new ArgumentNullException(nameof(node));
			if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));
			if (expectedType == null) throw new ArgumentNullException(nameof(expectedType));

			boundExpression = null;
			bindingError = null;

			var valueObj = node.GetValue(true);
			var typeName = node.GetTypeName(true);
			if (!bindingContext.TryResolveType(typeName, out var type))
			{
				bindingError = new ExpressionParserException(string.Format(Resources.EXCEPTION_BIND_UNABLETORESOLVETYPE, typeName), node);
				return false;
			}

			var typeDescription = TypeDescription.GetTypeDescription(type);
			if (valueObj == null && (typeDescription.IsNullable || !typeDescription.IsValueType))
				boundExpression = Expression.Constant(null, type);
			else if (type == typeof(int) && valueObj is string number && IsIntegerWithExponent(number))
			{
				// expressions saved by versions before 3.1.0 have '1e-3' typed as Int32
				boundExpression = Expression.Constant(ChangeType(number, typeof(double)), typeof(double));
			}
			else
			{
				var value = ChangeType(valueObj, type);
				boundExpression = Expression.Constant(value, type);
			}

			return true;
		}

		public static object ChangeType(object value, Type toType)
		{
			if (toType == null) throw new ArgumentNullException(nameof(toType));

			if (toType.GetTypeInfo().IsEnum)
				return Enum.Parse(toType, Convert.ToString(value, Constants.DefaultFormatProvider));

			// decimal conversion doesn't accept exponent by default
			if (toType == typeof(decimal) && value is string number)
				return decimal.Parse(number, NumberStyles.Number | NumberStyles.AllowExponent, Constants.DefaultFormatProvider);

			return Convert.ChangeType(value, toType, Constants.DefaultFormatProvider);
		}

		/// <summary>
		///     Checks for digits, exponent mark, optional sign and digits: '1e3', '1e+3', '1E-3'.
		/// </summary>
		private static bool IsIntegerWithExponent(string value)
		{
			var exponentIndex = value.IndexOfAny(new[] { 'e', 'E' });
			if (exponentIndex <= 0)
				return false;

			var exponentStart = exponentIndex + 1;
			if (exponentStart < value.Length && (value[exponentStart] == '+' || value[exponentStart] == '-'))
				exponentStart++;

			return exponentStart < value.Length && IsDigits(value, 0, exponentIndex) && IsDigits(value, exponentStart, value.Length);
		}
		private static bool IsDigits(string value, int start, int end)
		{
			for (var i = start; i < end; i++)
			{
				if (value[i] < '0' || value[i] > '9')
					return false;
			}

			return true;
		}
	}
}
