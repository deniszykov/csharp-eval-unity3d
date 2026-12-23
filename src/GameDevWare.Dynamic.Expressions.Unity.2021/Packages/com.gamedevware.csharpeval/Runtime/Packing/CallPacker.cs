using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

namespace GameDevWare.Dynamic.Expressions.Packing
{
	internal static class CallPacker
	{
		public static Dictionary<string, object> Pack(MethodCallExpression expression)
		{
			if (expression == null) throw new ArgumentNullException(nameof(expression));

			var arguments = expression.Arguments.ToArray();
			var argumentNames = expression.Method.GetParameters().ConvertAll(p => p.Name);

			var node = new Dictionary<string, object>(4) {
				{ Constants.EXPRESSION_TYPE_ATTRIBUTE, Constants.EXPRESSION_TYPE_CALL },
				{ Constants.METHOD_ATTRIBUTE, AnyPacker.Pack(expression.Method) },
				{ Constants.ARGUMENTS_ATTRIBUTE, AnyPacker.Pack(arguments, argumentNames) }
			};

			// static method has no target
			if (expression.Object != null) node.Add(Constants.EXPRESSION_ATTRIBUTE, AnyPacker.Pack(expression.Object));

			return node;
		}
	}
}
