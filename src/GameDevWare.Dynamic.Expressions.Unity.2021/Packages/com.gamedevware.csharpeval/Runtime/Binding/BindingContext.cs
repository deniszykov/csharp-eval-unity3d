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
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	internal sealed class BindingContext
	{
		private readonly ITypeResolver typeResolver;
		private List<Expression> nullPropagationTargets;

		public ReadOnlyCollection<ParameterExpression> Parameters { get; }
		public Type ResultType { get; }
		public Expression Global { get; }
		/// <summary>
		///     True if overflow in constant expressions is allowed.
		/// </summary>
		public bool IsUncheckedScope { get; private set; }
		/// <summary>
		///     Values of already bound constant expressions. Used by <see cref="ConstantEvaluator" />.
		/// </summary>
		public Dictionary<Expression, object> ConstantValues { get; }

		public BindingContext(ITypeResolver typeResolver, ReadOnlyCollection<ParameterExpression> parameters, Type resultType, Expression global,
			bool isUncheckedScope = false)
		{
			if (typeResolver == null) throw new ArgumentNullException(nameof(typeResolver));
			if (parameters == null) throw new ArgumentNullException(nameof(parameters));
			if (resultType == null) throw new ArgumentNullException(nameof(resultType));

			this.typeResolver = typeResolver;
			this.Parameters = parameters;
			this.ResultType = resultType;
			this.Global = global;
			this.IsUncheckedScope = isUncheckedScope;
			this.ConstantValues = new Dictionary<Expression, object>();
		}

		private BindingContext(BindingContext parentContext, ReadOnlyCollection<ParameterExpression> parameters, Type resultType)
		{
			this.typeResolver = parentContext.typeResolver;
			this.Parameters = parameters;
			this.ResultType = resultType;
			this.Global = parentContext.Global;
			this.IsUncheckedScope = parentContext.IsUncheckedScope;
			this.ConstantValues = parentContext.ConstantValues;
		}

		public bool TryResolveType(object typeName, out Type type)
		{
			type = null;
			if (typeName == null)
				return false;

			if (!TryGetTypeReference(typeName, out var typeReference) || !this.typeResolver.TryGetType(typeReference, out type))
				return false;

			return type != null;
		}
		public bool TryResolveMember(object memberName, out MemberDescription member)
		{
			member = this.TryResolveMembers(memberName, out var members) ? members[0] : null;
			return member != null;
		}
		/// <summary>
		///     Resolves all members matching the member reference. There could be a few of them because
		///     reference to a method has names of its parameters, but not their types.
		/// </summary>
		public bool TryResolveMembers(object memberName, out List<MemberDescription> resolvedMembers)
		{
			resolvedMembers = new List<MemberDescription>();
			if (!(memberName is SyntaxTreeNode memberNode)) return false;

			var typeName = memberNode.GetTypeName(false);
			if (typeName == null || !this.TryResolveType(typeName, out var type)) return false;

			var name = memberNode.GetName(false);
			if (name == null || !TryGetMethodReference(name, out var nameRef)) return false;

			var genericArguments = default(Type[]);
			if (nameRef.IsGenericType)
			{
				genericArguments = new Type[nameRef.TypeArguments.Count];
				for (var i = 0; i < genericArguments.Length; i++)
				{
					var typeArgument = nameRef.TypeArguments[i];
					if (!this.TryResolveType(typeArgument, out genericArguments[i])) return false;
				}
			}

			var typeDescription = TypeDescription.GetTypeDescription(type);
			var argumentNames = memberNode.GetArgumentNames(false);
			var members = nameRef.Name == ".ctor" ? typeDescription.Constructors : this.GetMembers(typeDescription, nameRef.Name);
			foreach (var declaredMember in members)
			{
				if (declaredMember.IsMethod && nameRef.TypeArguments.Count != declaredMember.GenericArgumentsCount)
					continue;

				var member = declaredMember;
				if ((declaredMember.IsMethod || declaredMember.IsConstructor) && argumentNames != null)
				{
					var paramsCount = declaredMember.GetParametersCount();
					if (paramsCount != argumentNames.Count)
					{
					}
					else if (paramsCount > 0)
					{
						for (var i = 0; i < paramsCount; i++)
						{
							var parameter = declaredMember.GetParameter(i);
							var parameterIndex = Constants.GetIndexAsString(parameter.Position);

							if (!argumentNames.TryGetValue(parameterIndex, out var argumentName)) break;

							if (!string.Equals(argumentName, parameter.Name, StringComparison.OrdinalIgnoreCase) &&
								!string.Equals(argumentName, parameterIndex, StringComparison.OrdinalIgnoreCase))
								break;

							if (i == paramsCount - 1 && TryMakeGenericMethod(ref member, genericArguments))
								resolvedMembers.Add(member);
						}
					}
					else if (TryMakeGenericMethod(ref member, genericArguments))
						resolvedMembers.Add(member);
				}
				else if (nameRef.TypeArguments.Count == declaredMember.GenericArgumentsCount)
				{
					if (TryMakeGenericMethod(ref member, genericArguments))
						resolvedMembers.Add(member);
				}
			}

			return resolvedMembers.Count > 0;
		}
		/// <summary>
		///     Returns members of the type which are accessible by expression.
		/// </summary>
		public MemberDescription[] GetMembers(TypeDescription typeDescription, string memberName)
		{
			if (typeDescription == null) throw new ArgumentNullException(nameof(typeDescription));
			if (memberName == null) throw new ArgumentNullException(nameof(memberName));

			var members = typeDescription.GetMembers(memberName);
			foreach (var member in members)
			{
				if (!this.IsAccessible(member))
					return Array.FindAll(members, this.IsAccessible);
			}

			return members;
		}
		public bool IsReadable(MemberDescription member)
		{
			if (member == null) throw new ArgumentNullException(nameof(member));

			if (!((MemberInfo)member is PropertyInfo property) || property.GetPublicGetter() != null)
				return this.IsAccessible(member);

			var getter = property.GetAnyGetter();
			return getter != null && this.IsNonPublicMemberAccessible(getter);
		}
		public bool IsAssignable(MemberDescription member)
		{
			if (member == null) throw new ArgumentNullException(nameof(member));

			var memberInfo = (MemberInfo)member;
			if (memberInfo is FieldInfo field && (field.IsInitOnly || field.IsLiteral))
				return false;
			if (!(memberInfo is PropertyInfo property) || property.GetPublicSetter() != null)
				return this.IsAccessible(member);

			var setter = property.GetAnySetter();
			return setter != null && this.IsNonPublicMemberAccessible(setter);
		}
		private bool IsAccessible(MemberDescription member)
		{
			return member.IsPublic || this.IsNonPublicMemberAccessible(member);
		}
		private bool IsNonPublicMemberAccessible(MemberInfo member)
		{
			return this.typeResolver is IMemberAccessResolver memberAccessResolver && memberAccessResolver.IsNonPublicMemberAccessible(member);
		}
		public bool TryGetParameter(string parameterName, out Expression parameter)
		{
			if (parameterName == null) throw new ArgumentNullException(nameof(parameterName));

			// ReSharper disable once ForCanBeConvertedToForeach
			for (var i = 0; i < this.Parameters.Count; i++)
			{
				parameter = this.Parameters[i];
				if (string.Equals(((ParameterExpression)parameter).Name, parameterName, StringComparison.Ordinal))
					return true;
			}

			parameter = null;
			return false;
		}
		public bool IsKnownType(Type type)
		{
			if (type == null) throw new ArgumentNullException(nameof(type));

			return this.typeResolver.IsKnownType(type);
		}
		public bool TryGetExtensionMethods(Type targetType, string methodName, out MemberDescription[] extensionMethods)
		{
			if (targetType == null) throw new ArgumentNullException(nameof(targetType));
			if (methodName == null) throw new ArgumentNullException(nameof(methodName));

			extensionMethods = null;

			if (!(this.typeResolver is IExtensionMethodResolver extensionMethodResolver) ||
				!extensionMethodResolver.TryGetExtensionMethods(targetType, methodName, out var methods) ||
				methods.Length == 0)
				return false;

			extensionMethods = new MemberDescription[methods.Length];
			for (var i = 0; i < methods.Length; i++)
			{
				extensionMethods[i] = FindMemberDescription(methods[i]);
				if (extensionMethods[i] == null)
					return false;
			}

			return true;
		}
		private static MemberDescription FindMemberDescription(MethodInfo method)
		{
			var declaringTypeDescription = TypeDescription.GetTypeDescription(method.DeclaringType);
			foreach (var member in declaringTypeDescription.GetMembers(method.Name))
			{
				if (member.Equals(method))
					return member;
			}

			return null;
		}

		public static bool TryGetTypeReference(object value, out TypeReference typeReference)
		{
			if (value == null) throw new ArgumentNullException(nameof(value));

			typeReference = null;

			if (value is TypeReference reference)
			{
				typeReference = reference;
				return true;
			}

			if (value is SyntaxTreeNode current)
			{
				var parts = new List<SyntaxTreeNode>(10);
				while (current != null)
				{
					var expressionType = current.GetExpressionType(false);
					if (expressionType != Constants.EXPRESSION_TYPE_PROPERTY_OR_FIELD &&
						expressionType != Constants.EXPRESSION_TYPE_MEMBER_RESOLVE &&
						expressionType != Constants.EXPRESSION_TYPE_TYPE_REFERENCE)
						return false;

					parts.Add(current);
					current = current.GetExpression(false);
				}

				var typeNameParts = default(List<string>);
				var typeArguments = default(List<TypeReference>);
				for (var p = 0; p < parts.Count; p++)
				{
					var part = parts[parts.Count - 1 - p]; // reverse order
					var arguments = part.GetTypeArguments(false);
					var typeNamePart = part.GetMemberName(true);
					if (typeNameParts == null) typeNameParts = new List<string>();
					var typeArgumentsCount = 0;
					if (arguments != null && arguments.Count > 0)
					{
						if (typeArguments == null) typeArguments = new List<TypeReference>(10);

						for (var i = 0; i < arguments.Count; i++)
						{
							var key = Constants.GetIndexAsString(i);
							if (!arguments.TryGetValue(key, out var typeArgumentObj) || typeArgumentObj == null) return false;

							if (!TryGetTypeReference(typeArgumentObj, out var typeArgumentTypeReference)) return false;

							typeArguments.Add(typeArgumentTypeReference);
							typeArgumentsCount++;
						}

						typeNamePart = typeNamePart + "`" + Constants.GetIndexAsString(typeArgumentsCount);
					}

					typeNameParts.Add(typeNamePart);
				}

				if (typeNameParts == null || typeNameParts.Count == 0 || (typeNameParts.Count == 1 && string.IsNullOrEmpty(typeNameParts[0])))
					typeReference = TypeReference.Empty;
				else
				{
					var rank = 0;
					if (value is SyntaxTreeNode valueNode && valueNode.TryGetValue(Constants.RANK_ATTRIBUTE, out var rankObj))
						rank = Convert.ToInt32(rankObj, Constants.DefaultFormatProvider);
					typeReference = new TypeReference(typeNameParts, typeArguments ?? TypeReference.EmptyTypeArguments, rank);
				}

				return true;
			}

			var typeName = Convert.ToString(value, Constants.DefaultFormatProvider);
			if (string.IsNullOrEmpty(typeName))
				typeReference = TypeReference.Empty;
			else
				typeReference = new TypeReference(new[] { typeName }, TypeReference.EmptyTypeArguments);

			return true;
		}
		public static bool TryGetMethodReference(object value, out TypeReference methodReference)
		{
			if (value == null) throw new ArgumentNullException(nameof(value));

			methodReference = null;

			if (value is TypeReference reference)
			{
				methodReference = reference;
				return true;
			}

			if (value is SyntaxTreeNode methodNameTree)
			{
				var typeArguments = default(List<TypeReference>);

				var arguments = methodNameTree.GetTypeArguments(false);
				var methodName = methodNameTree.GetMemberName(true);
				if (arguments != null && arguments.Count > 0)
				{
					typeArguments = new List<TypeReference>(10);

					for (var i = 0; i < arguments.Count; i++)
					{
						var key = Constants.GetIndexAsString(i);
						if (!arguments.TryGetValue(key, out var typeArgumentObj) || typeArgumentObj == null) return false; // cant get argument

						if (!TryGetTypeReference(typeArgumentObj, out var typeArgumentTypeReference)) return false; // type resolution failed

						if (ReferenceEquals(typeArgumentTypeReference, TypeReference.Empty)) return false; // no open generic methods are allowed

						typeArguments.Add(typeArgumentTypeReference);
					}
				}

				methodReference = new TypeReference(new[] { methodName }, typeArguments ?? TypeReference.EmptyTypeArguments);
				return true;
			}

			methodReference = new TypeReference(new[] { Convert.ToString(value, Constants.DefaultFormatProvider) }, TypeReference.EmptyTypeArguments);
			return true;
		}

		public BindingContext CreateNestedContext()
		{
			return this.CreateNestedContext(this.Parameters, this.ResultType);
		}
		public BindingContext CreateNestedScope(bool isUncheckedScope)
		{
			var nestedContext = this.CreateNestedContext();
			nestedContext.IsUncheckedScope = isUncheckedScope;
			return nestedContext;
		}
		public BindingContext CreateNestedContext(ReadOnlyCollection<ParameterExpression> newParameters, Type resultType)
		{
			if (newParameters == null) throw new ArgumentNullException(nameof(newParameters));
			if (resultType == null) throw new ArgumentNullException(nameof(resultType));

			return new BindingContext(this, newParameters, resultType);
		}

		public void RegisterNullPropagationTarget(Expression target)
		{
			if (target == null) throw new ArgumentNullException(nameof(target));

			if (this.nullPropagationTargets == null)
				this.nullPropagationTargets = new List<Expression>();
			this.nullPropagationTargets.Add(target);
		}
		public void CompleteNullPropagation(ref Expression expression)
		{
			if (expression == null || this.nullPropagationTargets == null || this.nullPropagationTargets.Count == 0)
				return;

			expression = ExpressionUtils.MakeNullPropagationExpression(this.nullPropagationTargets, expression);
		}
		private static bool TryMakeGenericMethod(ref MemberDescription methodDescription, Type[] typeArguments)
		{
			if (methodDescription == null) throw new ArgumentNullException(nameof(methodDescription));

			try
			{
				if (typeArguments != null)
					methodDescription = methodDescription.MakeGenericMethod(typeArguments);

				Debug.Assert(methodDescription != null, "methodDescription != null");

				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
