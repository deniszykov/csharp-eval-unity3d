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
using System.Linq.Expressions;
using System.Reflection;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	/// <summary>
	///     Computes values of numeric constant expressions e.g. '-1', '1 + 2', '(byte)3' or 'int.MaxValue'.
	/// </summary>
	internal static class ConstantEvaluator
	{
		private static readonly object NotConstant = new object();

		/// <summary>
		///     Reports overflow in the constant expression as an error, unless it is inside of 'unchecked' scope.
		/// </summary>
		public static bool TryCheckOverflow(SyntaxTreeNode node, BindingContext bindingContext, ref Expression expression, ref Exception bindingError)
		{
			if (node == null) throw new ArgumentNullException(nameof(node));
			if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));

			if (expression == null)
				return true;

			if (!IsOverflow(expression, bindingContext.ConstantValues) || bindingContext.IsUncheckedScope)
				return true;

			bindingError = new ExpressionParserException(string.Format(Resources.EXCEPTION_BIND_CONSTANTOVERFLOW, expression, expression.Type), node);
			expression = null;
			return false;
		}
		/// <summary>
		///     Checks if the last operation of the constant expression overflows its type.
		/// </summary>
		public static bool IsOverflow(Expression expression, Dictionary<Expression, object> knownValues)
		{
			if (expression == null) throw new ArgumentNullException(nameof(expression));

			TryEvaluate(expression, knownValues, out _, out var isOverflow);

			// '(byte?)300' is conversion of the constant to 'byte' and then to 'byte?'
			var nullableType = Nullable.GetUnderlyingType(expression.Type);
			if (nullableType != null && IsSupported(nullableType) && expression is UnaryExpression conversion &&
				(conversion.NodeType == ExpressionType.Convert || conversion.NodeType == ExpressionType.ConvertChecked) &&
				TryEvaluate(conversion.Operand, knownValues, out var operand, out _))
			{
				TryConvert(operand, ReflectionUtils.GetTypeCode(conversion.Operand.Type), ReflectionUtils.GetTypeCode(nullableType), out _, out isOverflow);
			}

			return isOverflow;
		}
		/// <summary>
		///     Computes value of the constant expression.
		/// </summary>
		/// <param name="expression">Expression to compute.</param>
		/// <param name="knownValues">Already computed values. Could be null.</param>
		/// <param name="value">Value of the same type as the expression. On overflow it is a truncated value.</param>
		/// <param name="isOverflow">True if the last operation of the expression overflows its type.</param>
		/// <returns>True if it is a numeric constant expression, otherwise false.</returns>
		public static bool TryEvaluate(Expression expression, Dictionary<Expression, object> knownValues, out object value, out bool isOverflow)
		{
			if (expression == null) throw new ArgumentNullException(nameof(expression));

			value = null;
			isOverflow = false;

			if (!IsSupported(expression.Type))
				return false;

			if (expression is ConstantExpression constantExpression)
			{
				value = constantExpression.Value;
				return true;
			}

			if (expression is MemberExpression memberExpression)
			{
				if (!(memberExpression.Member is FieldInfo field) || !field.IsLiteral)
					return false;

				value = field.GetValue(null);
				return value != null;
			}

			if (knownValues != null && knownValues.TryGetValue(expression, out value))
			{
				if (!ReferenceEquals(value, NotConstant))
					return true;

				value = null;
				return false;
			}

			var isConstant = false;
			if (expression is UnaryExpression unaryExpression)
				isConstant = TryEvaluateUnary(unaryExpression, knownValues, out value, out isOverflow);
			else if (expression is BinaryExpression binaryExpression)
				isConstant = TryEvaluateBinary(binaryExpression, knownValues, out value, out isOverflow);

			if (knownValues != null)
				knownValues[expression] = isConstant ? value : NotConstant;

			return isConstant;
		}

		private static bool TryEvaluateUnary(UnaryExpression expression, Dictionary<Expression, object> knownValues, out object value, out bool isOverflow)
		{
			value = null;
			isOverflow = false;

			if (expression.Operand == null || !IsPredefinedOperator(expression.Method) ||
				!TryEvaluate(expression.Operand, knownValues, out var operand, out _))
				return false;

			var typeCode = ReflectionUtils.GetTypeCode(expression.Type);

			// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
			switch (expression.NodeType)
			{
				case ExpressionType.Convert:
				case ExpressionType.ConvertChecked:
					return TryConvert(operand, ReflectionUtils.GetTypeCode(expression.Operand.Type), typeCode, out value, out isOverflow);
				case ExpressionType.UnaryPlus:
					value = operand;
					return expression.Type == expression.Operand.Type;
				case ExpressionType.Negate:
				case ExpressionType.NegateChecked:
					switch (typeCode)
					{
						case TypeCode.Int32: return TryCompute(ExpressionType.Subtract, 0, operand, typeCode, out value, out isOverflow);
						case TypeCode.Int64: return TryCompute(ExpressionType.Subtract, 0L, operand, typeCode, out value, out isOverflow);
						case TypeCode.Single: value = -(float)operand; return true;
						case TypeCode.Double: value = -(double)operand; return true;
						case TypeCode.Decimal: value = -(decimal)operand; return true;
						default: return false;
					}
				case ExpressionType.Not:
					switch (typeCode)
					{
						case TypeCode.Int32: value = ~(int)operand; return true;
						case TypeCode.UInt32: value = ~(uint)operand; return true;
						case TypeCode.Int64: value = ~(long)operand; return true;
						case TypeCode.UInt64: value = ~(ulong)operand; return true;
						default: return false;
					}
				default: return false;
			}
		}
		private static bool TryEvaluateBinary(BinaryExpression expression, Dictionary<Expression, object> knownValues, out object value, out bool isOverflow)
		{
			value = null;
			isOverflow = false;

			var isShift = expression.NodeType == ExpressionType.LeftShift || expression.NodeType == ExpressionType.RightShift;
			if (expression.Type != expression.Left.Type || expression.Right.Type != (isShift ? typeof(int) : expression.Left.Type) ||
				!IsPredefinedOperator(expression.Method))
				return false;

			// right operand is evaluated first because it is not nested in long expressions
			if (!TryEvaluate(expression.Right, knownValues, out var right, out _) || !TryEvaluate(expression.Left, knownValues, out var left, out _))
				return false;

			return TryCompute(expression.NodeType, left, right, ReflectionUtils.GetTypeCode(expression.Type), out value, out isOverflow);
		}
		private static bool TryCompute(ExpressionType operation, object left, object right, TypeCode typeCode, out object value, out bool isOverflow)
		{
			value = null;
			isOverflow = false;

			// ReSharper disable once SwitchStatementMissingSomeEnumCasesNoDefault
			switch (typeCode)
			{
				case TypeCode.Int32:
				case TypeCode.Int64:
					if (!TryComputeSigned(operation, Convert.ToInt64(left, Constants.DefaultFormatProvider), Convert.ToInt64(right, Constants.DefaultFormatProvider),
							typeCode == TypeCode.Int32, out var signedValue, out isOverflow))
						return false;

					if (typeCode == TypeCode.Int64)
						value = signedValue;
					else
					{
						value = unchecked((int)signedValue);
						isOverflow = isOverflow || signedValue < int.MinValue || signedValue > int.MaxValue;
					}

					return true;
				case TypeCode.UInt32:
				case TypeCode.UInt64:
					if (!TryComputeUnsigned(operation, Convert.ToUInt64(left, Constants.DefaultFormatProvider),
							right is int shiftCount ? unchecked((ulong)shiftCount) : Convert.ToUInt64(right, Constants.DefaultFormatProvider), typeCode == TypeCode.UInt32, out var unsignedValue, out isOverflow))
						return false;

					if (typeCode == TypeCode.UInt64)
						value = unsignedValue;
					else
					{
						value = unchecked((uint)unsignedValue);
						isOverflow = isOverflow || unsignedValue > uint.MaxValue;
					}

					return true;
				case TypeCode.Single:
				case TypeCode.Double:
					if (!TryComputeReal(operation, Convert.ToDouble(left, Constants.DefaultFormatProvider), Convert.ToDouble(right, Constants.DefaultFormatProvider),
							out var realValue))
						return false;

					value = typeCode == TypeCode.Double ? realValue : (object)(float)realValue;
					return true;
				case TypeCode.Decimal: return TryComputeDecimal(operation, (decimal)left, (decimal)right, out value, out isOverflow);
				default: return false;
			}
		}
		private static bool TryComputeSigned(ExpressionType operation, long left, long right, bool is32Bit, out long value, out bool isOverflow)
		{
			value = 0;
			isOverflow = false;

			unchecked
			{
				// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
				switch (operation)
				{
					case ExpressionType.Add:
					case ExpressionType.AddChecked:
						value = left + right;
						isOverflow = ((left ^ value) & (right ^ value)) < 0;
						return true;
					case ExpressionType.Subtract:
					case ExpressionType.SubtractChecked:
						value = left - right;
						isOverflow = ((left ^ right) & (left ^ value)) < 0;
						return true;
					case ExpressionType.Multiply:
					case ExpressionType.MultiplyChecked:
						value = left * right;
						isOverflow = left != 0 && ((left == -1 && right == long.MinValue) || (right == -1 && left == long.MinValue) || value / left != right);
						return true;
					case ExpressionType.Divide:
						if (right == 0)
							return false;

						isOverflow = right == -1 && left == long.MinValue;
						value = right == -1 ? -left : left / right;
						return true;
					case ExpressionType.Modulo:
						if (right == 0)
							return false;

						value = right == -1 ? 0 : left % right;
						return true;
					case ExpressionType.And: value = left & right; return true;
					case ExpressionType.Or: value = left | right; return true;
					case ExpressionType.ExclusiveOr: value = left ^ right; return true;
					case ExpressionType.LeftShift: value = is32Bit ? (int)left << (int)right : left << (int)right; return true;
					case ExpressionType.RightShift: value = is32Bit ? (int)left >> (int)right : left >> (int)right; return true;
					default: return false;
				}
			}
		}
		private static bool TryComputeUnsigned(ExpressionType operation, ulong left, ulong right, bool is32Bit, out ulong value, out bool isOverflow)
		{
			value = 0;
			isOverflow = false;

			unchecked
			{
				// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
				switch (operation)
				{
					case ExpressionType.Add:
					case ExpressionType.AddChecked:
						value = left + right;
						isOverflow = value < left;
						return true;
					case ExpressionType.Subtract:
					case ExpressionType.SubtractChecked:
						value = left - right;
						isOverflow = left < right;
						return true;
					case ExpressionType.Multiply:
					case ExpressionType.MultiplyChecked:
						value = left * right;
						isOverflow = left != 0 && value / left != right;
						return true;
					case ExpressionType.Divide:
						if (right == 0)
							return false;

						value = left / right;
						return true;
					case ExpressionType.Modulo:
						if (right == 0)
							return false;

						value = left % right;
						return true;
					case ExpressionType.And: value = left & right; return true;
					case ExpressionType.Or: value = left | right; return true;
					case ExpressionType.ExclusiveOr: value = left ^ right; return true;
					case ExpressionType.LeftShift: value = is32Bit ? (uint)left << (int)right : left << (int)right; return true;
					case ExpressionType.RightShift: value = is32Bit ? (uint)left >> (int)right : left >> (int)right; return true;
					default: return false;
				}
			}
		}
		private static bool TryComputeReal(ExpressionType operation, double left, double right, out double value)
		{
			value = 0;

			// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
			switch (operation)
			{
				case ExpressionType.Add:
				case ExpressionType.AddChecked: value = left + right; return true;
				case ExpressionType.Subtract:
				case ExpressionType.SubtractChecked: value = left - right; return true;
				case ExpressionType.Multiply:
				case ExpressionType.MultiplyChecked: value = left * right; return true;
				case ExpressionType.Divide: value = left / right; return true;
				case ExpressionType.Modulo: value = left % right; return true;
				default: return false;
			}
		}
		private static bool TryComputeDecimal(ExpressionType operation, decimal left, decimal right, out object value, out bool isOverflow)
		{
			value = null;
			isOverflow = false;

			try
			{
				// ReSharper disable once SwitchStatementHandlesSomeKnownEnumValuesWithDefault
				switch (operation)
				{
					case ExpressionType.Add:
					case ExpressionType.AddChecked: value = left + right; return true;
					case ExpressionType.Subtract:
					case ExpressionType.SubtractChecked: value = left - right; return true;
					case ExpressionType.Multiply:
					case ExpressionType.MultiplyChecked: value = left * right; return true;
					case ExpressionType.Divide:
						if (right == 0)
							return false;

						value = left / right;
						return true;
					case ExpressionType.Modulo:
						if (right == 0)
							return false;

						value = left % right;
						return true;
					default: return false;
				}
			}
			catch (OverflowException)
			{
				isOverflow = true; // decimal can't be truncated
				return false;
			}
		}
		private static bool TryConvert(object value, TypeCode fromType, TypeCode toType, out object result, out bool isOverflow)
		{
			result = null;
			isOverflow = false;

			if (fromType == toType)
			{
				result = value;
				return true;
			}

			var isRealSource = fromType == TypeCode.Single || fromType == TypeCode.Double || fromType == TypeCode.Decimal;
			if (toType == TypeCode.Single || toType == TypeCode.Double || toType == TypeCode.Decimal)
			{
				try
				{
					if (fromType == TypeCode.Char)
						value = (int)(char)value; // char is not convertible to real number by 'Convert'

					result = Convert.ChangeType(value, toType, Constants.DefaultFormatProvider);
					return true;
				}
				catch (OverflowException)
				{
					isOverflow = true;
					return false;
				}
			}

			ulong bits;
			bool isNegative;
			if (isRealSource)
			{
				if (!TryTruncate(value, fromType, out bits, out isNegative))
				{
					isOverflow = true; // result is unspecified
					return false;
				}
			}
			else if (fromType == TypeCode.Char)
			{
				bits = (char)value;
				isNegative = false;
			}
			else if (NumberUtils.IsSignedInteger(fromType))
			{
				var signedValue = Convert.ToInt64(value, Constants.DefaultFormatProvider);
				bits = unchecked((ulong)signedValue);
				isNegative = signedValue < 0;
			}
			else
			{
				bits = Convert.ToUInt64(value, Constants.DefaultFormatProvider);
				isNegative = false;
			}

			unchecked
			{
				// ReSharper disable once SwitchStatementMissingSomeEnumCasesNoDefault
				switch (toType)
				{
					case TypeCode.SByte: result = (sbyte)bits; isOverflow = !IsInRange(bits, isNegative, sbyte.MinValue, (ulong)sbyte.MaxValue); return true;
					case TypeCode.Int16: result = (short)bits; isOverflow = !IsInRange(bits, isNegative, short.MinValue, (ulong)short.MaxValue); return true;
					case TypeCode.Int32: result = (int)bits; isOverflow = !IsInRange(bits, isNegative, int.MinValue, int.MaxValue); return true;
					case TypeCode.Int64: result = (long)bits; isOverflow = !IsInRange(bits, isNegative, long.MinValue, long.MaxValue); return true;
					case TypeCode.Byte: result = (byte)bits; isOverflow = !IsInRange(bits, isNegative, 0, byte.MaxValue); return true;
					case TypeCode.Char: result = (char)bits; isOverflow = !IsInRange(bits, isNegative, 0, char.MaxValue); return true;
					case TypeCode.UInt16: result = (ushort)bits; isOverflow = !IsInRange(bits, isNegative, 0, ushort.MaxValue); return true;
					case TypeCode.UInt32: result = (uint)bits; isOverflow = !IsInRange(bits, isNegative, 0, uint.MaxValue); return true;
					case TypeCode.UInt64: result = bits; isOverflow = isNegative; return true;
					default: return false;
				}
			}
		}
		/// <summary>
		///     Drops fraction of the real number. Fails if the value doesn't fit into <see cref="long" /> or <see cref="ulong" />.
		/// </summary>
		private static bool TryTruncate(object value, TypeCode fromType, out ulong bits, out bool isNegative)
		{
			bits = 0;
			isNegative = false;

			if (fromType == TypeCode.Decimal)
			{
				var decimalValue = decimal.Truncate((decimal)value);
				if (decimalValue < long.MinValue || decimalValue > ulong.MaxValue)
					return false;

				isNegative = decimalValue < 0;
				bits = isNegative ? unchecked((ulong)(long)decimalValue) : (ulong)decimalValue;
				return true;
			}

			var realValue = Convert.ToDouble(value, Constants.DefaultFormatProvider);
			if (!(realValue >= -9223372036854775808.0 && realValue < 18446744073709551616.0)) // NaN is also not in range
				return false;

			isNegative = realValue <= -1.0;
			bits = realValue < 0 ? unchecked((ulong)(long)realValue) : (ulong)realValue;
			return true;
		}
		private static bool IsInRange(ulong bits, bool isNegative, long minValue, ulong maxValue)
		{
			return isNegative ? unchecked((long)bits) >= minValue : bits <= maxValue;
		}

		private static bool IsSupported(Type type)
		{
			if (type.GetTypeInfo().IsEnum)
				return false;

			var typeCode = ReflectionUtils.GetTypeCode(type);
			return typeCode == TypeCode.Char || NumberUtils.IsNumber(typeCode);
		}
		private static bool IsPredefinedOperator(MethodInfo method)
		{
			return method == null || method.DeclaringType == typeof(decimal);
		}
	}
}
