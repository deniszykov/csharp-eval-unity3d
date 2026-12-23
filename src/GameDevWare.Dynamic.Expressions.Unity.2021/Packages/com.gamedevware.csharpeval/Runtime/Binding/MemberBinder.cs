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
using System.Linq;
using System.Linq.Expressions;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	internal static class MemberBinder
	{
		public static bool TryBind
			(SyntaxTreeNode node, BindingContext bindingContext, TypeDescription expectedType, out Expression boundExpression, out Exception bindingError)
		{
			if (node == null) throw new ArgumentNullException(nameof(node));
			if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));
			if (expectedType == null) throw new ArgumentNullException(nameof(expectedType));

			boundExpression = null;
			bindingError = null;

			var target = default(Expression);
			var targetNode = node.GetExpression(false);
			var memberNode = node.GetMember(false);
			if (memberNode != null && bindingContext.TryResolveMember(memberNode, out var member) && bindingContext.IsReadable(member))
			{
				if (targetNode != null && !AnyBinder.TryBind(targetNode, bindingContext, TypeDescription.ObjectType, out target, out bindingError)) return false;

				boundExpression = Expression.MakeMemberAccess(target, member);
				return true;
			}

			var isStatic = false;
			var propertyOrFieldName = node.GetMemberName(true);
			var useNullPropagation = node.GetUseNullPropagation(false);
			if (bindingContext.TryResolveType(targetNode, out var targetType))
			{
				target = null;
				isStatic = true;
			}
			else if (targetNode == null)
			{
				target = bindingContext.Global;
				targetType = target != null ? target.Type : null;
				isStatic = false;

				switch (propertyOrFieldName)
				{
					case Constants.VALUE_NULL_STRING:
						boundExpression = ExpressionUtils.NullConstant;
						return true;
					case Constants.VALUE_TRUE_STRING:
						boundExpression = ExpressionUtils.TrueConstant;
						return true;
					case Constants.VALUE_FALSE_STRING:
						boundExpression = ExpressionUtils.TrueConstant;
						return false;
					default:
						if (bindingContext.TryGetParameter(propertyOrFieldName, out boundExpression))
							return true;

						break;
				}
			}
			else if (AnyBinder.TryBind(targetNode, bindingContext, TypeDescription.ObjectType, out target, out bindingError))
			{
				Debug.Assert(target != null, "target != null");

				targetType = target.Type;
				isStatic = false;
			}
			else
			{
				target = null;
				targetType = null;
			}

			if (target == null && targetType == null)
			{
				if (bindingError == null)
					bindingError = new ExpressionParserException(string.Format(Resources.EXCEPTION_BIND_UNABLETORESOLVENAME, propertyOrFieldName), node);
				return false;
			}

			Debug.Assert(targetType != null, "type != null");

			var targetTypeDescription = TypeDescription.GetTypeDescription(targetType);
			var foundMember = default(MemberDescription);
			if (isStatic && targetTypeDescription.IsEnum)
			{
				var fieldMemberDescription = bindingContext.GetMembers(targetTypeDescription, propertyOrFieldName).FirstOrDefault(m => m.IsStatic);
				if (fieldMemberDescription == null)
				{
					bindingError = new ExpressionParserException(
						string.Format(Resources.EXCEPTION_BIND_UNABLETORESOLVEMEMBERONTYPE, propertyOrFieldName, targetType), node);
					return false;
				}

				boundExpression = fieldMemberDescription.ConstantValueExpression;
			}
			else
			{
				foreach (var declaredMember in bindingContext.GetMembers(targetTypeDescription, propertyOrFieldName))
				{
					if (declaredMember.IsStatic != isStatic)
						continue;

					foundMember = foundMember ?? declaredMember;

					if (!declaredMember.IsPropertyOrField || !bindingContext.IsReadable(declaredMember))
						continue;

					if (declaredMember.TryMakeAccessor(target, out boundExpression))
						break;
				}
			}

			if (boundExpression == null)
			{
				if (foundMember != null)
				{
					bindingError = new ExpressionParserException(
						string.Format(Resources.EXCEPTION_BIND_UNABLETOBINDMEMBER, propertyOrFieldName, targetType), node);
				}
				else
				{
					bindingError = new ExpressionParserException(
						string.Format(Resources.EXCEPTION_BIND_UNABLETORESOLVEMEMBERONTYPE, propertyOrFieldName, targetType), node);
				}

				return false;
			}

			if (useNullPropagation && isStatic)
			{
				bindingError = new ExpressionParserException(string.Format(Resources.EXCEPTION_BIND_UNABLETOAPPLYNULLCONDITIONALOPERATORONTYPEREF,
					targetType));
				return false;
			}

			if (useNullPropagation && targetTypeDescription.CanBeNull)
				bindingContext.RegisterNullPropagationTarget(target);

			if (targetTypeDescription.IsAssignableFrom(typeof(Type)) &&
				!bindingContext.IsKnownType(typeof(Type)) &&
				!bindingContext.IsKnownType(targetType))
			{
				bindingError = new ExpressionParserException(
					string.Format(Resources.EXCEPTION_BIND_RESTRICTED_MEMBER_INVOCATION, propertyOrFieldName, targetType, typeof(ITypeResolver)), node);
				return false;
			}

			return true;
		}
	}
}
