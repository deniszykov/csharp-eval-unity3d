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
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using GameDevWare.Dynamic.Expressions.Properties;

namespace GameDevWare.Dynamic.Expressions.Binding
{
	internal sealed class MemberDescription : IEquatable<MemberDescription>, IEquatable<MemberInfo>, IComparable<MemberDescription>
	{
		public const float QUALITY_EXACT_MATCH = 1.0f;
		public const float QUALITY_INCOMPATIBLE = 0.0f;
		private const float QUALITY_PARAMS_ARRAY_PENALTY = 0.001f; // an expanded 'params' call loses to an equally good normal one
		public readonly Expression ConstantValueExpression;
		public readonly TypeDescription DeclaringType;
		public readonly Type[] GenericArguments;
		public readonly int GenericArgumentsCount;
		private readonly MemberDescription genericDefinition;
		public readonly MemberDescription GetAccessor;
		public readonly bool HasByRefLikeParameters;
		/// <summary>
		///     True if last parameter is declared with 'params' keyword.
		/// </summary>
		public readonly bool HasParamsArray;

		private readonly int hashCode;
		public readonly bool IsConstructor;
		public readonly bool IsImplicitOperator;
		public readonly bool IsMethod;
		public readonly bool IsPropertyOrField;
		/// <summary>
		///     True for public member or property with at least one public accessor.
		/// </summary>
		public readonly bool IsPublic;
		public readonly bool IsStatic;
		private readonly MemberInfo member;
		private readonly Dictionary<TypeTuple, MemberDescription> methodInstantiations;

		public readonly string Name;
		private readonly ParameterInfo[] parameters;
		private readonly Dictionary<string, ParameterInfo> parametersByName;
		public readonly Type ResultType;
		private readonly ParameterInfo returnParameter;

		public MemberDescription(TypeDescription declaringType, PropertyInfo property)
		{
			if (declaringType == null) throw new ArgumentNullException(nameof(declaringType));
			if (property == null) throw new ArgumentNullException(nameof(property));

			this.member = property;
			this.hashCode = property.GetHashCode();
			this.Name = property.Name;
			this.DeclaringType = declaringType;
			this.ResultType = property.PropertyType;
			this.IsStatic = property.IsStatic();
			this.IsPublic = property.GetPublicGetter() != null || property.GetPublicSetter() != null;
			this.IsPropertyOrField = true;
			var constantValue = (property.Attributes & PropertyAttributes.HasDefault) != 0 ? property.GetConstantValue() : null;
			this.ConstantValueExpression = constantValue != null ? Expression.Constant(constantValue) : null;

			var getter = property.GetPublicGetter();
			if (getter == null)
				return;

			this.GetAccessor = new MemberDescription(declaringType, getter);

			this.parameters = this.GetAccessor.parameters;
			this.parametersByName = this.GetAccessor.parametersByName;
			this.returnParameter = this.GetAccessor.returnParameter;
			this.HasParamsArray = this.GetAccessor.HasParamsArray;
		}
		public MemberDescription(TypeDescription declaringType, FieldInfo field)
		{
			if (declaringType == null) throw new ArgumentNullException(nameof(declaringType));
			if (field == null) throw new ArgumentNullException(nameof(field));

			this.member = field;
			this.hashCode = field.GetHashCode();
			this.Name = field.Name;
			this.DeclaringType = declaringType;
			this.ResultType = field.FieldType;
			var constantValue = (field.Attributes & (FieldAttributes.HasDefault | FieldAttributes.Literal)) != 0 ?
#if NETSTANDARD
				field.IsStatic ? field.GetValue(null) : null :
#else
				field.GetRawConstantValue() :
#endif
				null;
			if (declaringType.IsEnum && constantValue != null)
				this.ConstantValueExpression = Expression.Constant(Enum.ToObject(declaringType, constantValue), declaringType);
			else
				this.ConstantValueExpression = constantValue != null ? Expression.Constant(constantValue) : null;

			this.IsStatic = field.IsStatic;
			this.IsPublic = field.IsPublic;
			this.IsPropertyOrField = true;
		}
		public MemberDescription(TypeDescription declaringType, MethodInfo method, MemberDescription genericMethodDefinition = null)
		{
			if (declaringType == null) throw new ArgumentNullException(nameof(declaringType));
			if (method == null) throw new ArgumentNullException(nameof(method));

			this.Name = method.IsGenericMethod ? TypeNameUtils.RemoveGenericSuffix(method.Name) : method.Name;
			this.DeclaringType = declaringType;
			this.ResultType = method.ReturnType;
			this.member = method;
			this.parameters = method.GetParameters();
			this.parametersByName = this.parameters.ToDictionary(GetParameterName, StringComparer.Ordinal);
			this.returnParameter = method.ReturnParameter;
			this.hashCode = method.GetHashCode();
			if (method.IsGenericMethod)
			{
				this.GenericArguments = method.GetGenericArguments();
				this.GenericArgumentsCount = this.GenericArguments.Length;
				if (method.IsGenericMethodDefinition)
				{
					this.methodInstantiations = new Dictionary<TypeTuple, MemberDescription>();
					this.genericDefinition = this;
				}
				else
				{
					if (genericMethodDefinition == null) genericMethodDefinition = new MemberDescription(declaringType, method.GetGenericMethodDefinition());

					this.methodInstantiations = genericMethodDefinition.methodInstantiations;
					this.genericDefinition = genericMethodDefinition;
				}
			}

			this.HasByRefLikeParameters = this.parameters.Any(parameter =>
					TypeDescription.HasByRefLikeAttribute(parameter) || TypeDescription.HasByRefLikeAttribute(parameter.ParameterType)) ||
				TypeDescription.HasByRefLikeAttribute(this.returnParameter);
			this.HasParamsArray = IsParamsArray(this.parameters);
			this.IsMethod = true;
			this.IsStatic = method.IsStatic;
			this.IsPublic = method.IsPublic;
			this.IsImplicitOperator = method.IsSpecialName && this.Name == "op_Implicit";
		}
		public MemberDescription(TypeDescription declaringType, ConstructorInfo constructor)
		{
			if (declaringType == null) throw new ArgumentNullException(nameof(declaringType));
			if (constructor == null) throw new ArgumentNullException(nameof(constructor));

			this.Name = constructor.Name;
			this.DeclaringType = declaringType;
			this.ResultType = declaringType;
			this.member = constructor;
			this.parameters = constructor.GetParameters();
			this.parametersByName = this.parameters.ToDictionary(GetParameterName, StringComparer.Ordinal);
			this.returnParameter = null;
			this.hashCode = constructor.GetHashCode();
			this.GenericArgumentsCount = constructor.IsGenericMethod ? constructor.GetGenericArguments().Length : 0;

			this.HasByRefLikeParameters = this.parameters.Any(parameter => TypeDescription.HasByRefLikeAttribute(parameter.ParameterType));
			this.HasParamsArray = IsParamsArray(this.parameters);
			this.IsConstructor = true;
			this.IsStatic = constructor.IsStatic;
			this.IsPublic = constructor.IsPublic;
		}

		public ParameterInfo GetParameter(int parameterIndex)
		{
			if (parameterIndex < -1 || parameterIndex >= this.GetParametersCount()) throw new ArgumentOutOfRangeException(nameof(parameterIndex));

			if (parameterIndex == -1)
				return this.returnParameter;

			return this.parameters[parameterIndex];
		}
		public Type GetParameterType(int parameterIndex)
		{
			if (parameterIndex < -1 || parameterIndex >= this.GetParametersCount()) throw new ArgumentOutOfRangeException(nameof(parameterIndex));

			if (parameterIndex == -1)
				return this.returnParameter?.ParameterType;

			return this.parameters[parameterIndex].ParameterType;
		}
		public string GetParameterName(int parameterIndex)
		{
			if (parameterIndex < -1 || parameterIndex >= this.GetParametersCount()) throw new ArgumentOutOfRangeException(nameof(parameterIndex));

			if (parameterIndex == -1)
				return this.returnParameter != null ? GetParameterName(this.returnParameter) : null;

			return GetParameterName(this.parameters[parameterIndex]);
		}
		public int GetParametersCount()
		{
			if (this.parameters == null)
				return 0;

			return this.parameters.Length;
		}

		public MemberDescription MakeGenericMethod(Type[] genericArguments)
		{
			if (genericArguments == null) throw new ArgumentNullException(nameof(genericArguments));
			if (!this.IsMethod) throw new InvalidOperationException($"Can't instantiate not method '{this.member}'.");
			if (this.GenericArgumentsCount <= 0) throw new InvalidOperationException($"Can't instantiate non-generic method '{this.member}'.");

			var key = new TypeTuple(genericArguments);
			var instantiatedMethodDescription = default(MemberDescription);
			lock (this.methodInstantiations)
			{
				if (this.methodInstantiations.TryGetValue(key, out instantiatedMethodDescription))
					return instantiatedMethodDescription;
			}

			var instantiatedMethod = ((MethodInfo)this.genericDefinition).MakeGenericMethod(genericArguments);
			instantiatedMethodDescription = new MemberDescription(this.DeclaringType, instantiatedMethod, this.genericDefinition);
			lock (this.methodInstantiations) this.methodInstantiations[key] = instantiatedMethodDescription;
			return instantiatedMethodDescription;
		}

		public bool TryMakeAccessor(Expression target, out Expression expression)
		{
			if (!this.IsStatic && target == null) throw new ArgumentNullException(nameof(target));

			var field = this.member as FieldInfo;
			var propertyInfo = this.member as PropertyInfo;
			var accessor = this.GetAccessor;
			if (field != null)
				expression = Expression.Field(target, field);
			else if (accessor != null && this.parameters.Length == 0)
				expression = Expression.Property(target, (MethodInfo)accessor.member);
			else if (propertyInfo != null)
				expression = Expression.Property(target, propertyInfo);
			else
				expression = null;

			return expression != null;
		}
		public bool TryMakeConversion(Expression valueExpression, out Expression expression, bool checkedConversion)
		{
			if (valueExpression == null) throw new ArgumentNullException(nameof(valueExpression));

			expression = null;

			var method = this.member as MethodInfo;
			if (method == null)
				return false;

			var valueType = TypeDescription.GetTypeDescription(valueExpression.Type);
			var resultType = TypeDescription.GetTypeDescription(method.ReturnType);
			var liftedConversion = valueType.IsNullable;

			if (!resultType.CanBeNull)
				resultType = liftedConversion ? resultType.GetNullableType() : resultType;

			expression = checkedConversion ?
				Expression.ConvertChecked(valueExpression, resultType, method) :
				Expression.Convert(valueExpression, resultType, method);
			return true;
		}
		/// <summary>
		///     Makes a call to the overload which fits types of the arguments best.
		/// </summary>
		public static bool TryMakeBestCall
			(List<MemberDescription> overloads, Expression target, ArgumentsTree argumentsTree, BindingContext bindingContext, out Expression expression)
		{
			if (overloads == null) throw new ArgumentNullException(nameof(overloads));

			expression = null;
			var bestQuality = QUALITY_INCOMPATIBLE;
			foreach (var overload in overloads)
			{
				if (!overload.IsMethod && !overload.IsConstructor)
					continue;
				if (target == null && !overload.IsStatic && !overload.IsConstructor)
					continue;

				if (!overload.TryMakeCall(target, argumentsTree, bindingContext, out var callExpression, out var quality))
					continue;

				if (expression != null && !(quality > bestQuality))
					continue;

				expression = callExpression;
				bestQuality = quality;
			}

			return expression != null;
		}
		public bool TryMakeCall(Expression target, ArgumentsTree argumentsTree, BindingContext bindingContext, out Expression expression, out float expressionQuality)
		{
			return this.TryMakeCall(target, argumentsTree, bindingContext, false, out expression, out expressionQuality);
		}
		/// <summary>
		///     Makes a call expression. An extension call passes <paramref name="target" /> as the method's first argument
		///     and shifts every positional argument of <paramref name="argumentsTree" /> by one.
		/// </summary>
		public bool TryMakeCall
		(
			Expression target,
			ArgumentsTree argumentsTree,
			BindingContext bindingContext,
			bool isExtensionCall,
			out Expression expression,
			out float expressionQuality
		)
		{
			if (argumentsTree == null) throw new ArgumentNullException(nameof(argumentsTree));
			if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));
			if (!this.IsStatic && !this.IsConstructor && target == null) throw new ArgumentNullException(nameof(target));
			if (isExtensionCall && target == null) throw new ArgumentNullException(nameof(target));

			expression = null;
			expressionQuality = QUALITY_INCOMPATIBLE;

			if (this.parameters == null) // not a method, constructor, indexer
				return false;

			var argumentOffset = isExtensionCall ? 1 : 0;
			if (isExtensionCall && (!this.IsStatic || this.parameters.Length == 0))
				return false;

			// check argument count
			if (argumentsTree.Count + argumentOffset > this.parameters.Length && !this.HasParamsArray)
				return false; // not all arguments are bound to parameters

			var requiredParametersCount = this.parameters.Length - this.parameters.Count(p => p.IsOptional);
			if (this.HasParamsArray && !this.parameters[this.parameters.Length - 1].IsOptional)
				requiredParametersCount--; // 'params' array could be empty
			if (argumentsTree.Count + argumentOffset < requiredParametersCount)
				return false; // not all required parameters has values

			// bind arguments
			var parametersQuality = 0.0f;
			var arguments = default(Expression[]);
			var paramsArrayIndex = this.HasParamsArray ? this.parameters.Length - 1 : int.MaxValue;
			var paramsArrayElements = this.HasParamsArray ? this.CreateParamsArrayElements(argumentsTree, paramsArrayIndex - argumentOffset) : null;
			var isExpandedCall = false;
			if (isExtensionCall)
			{
				var receiver = target;
				if (!ExpressionUtils.TryCoerceType(ref receiver, this.parameters[0].ParameterType, out var receiverQuality) || receiverQuality <= 0)
					return false; // failed to bind receiver

				arguments = new Expression[this.parameters.Length];
				arguments[0] = receiver;
				parametersQuality += receiverQuality;
			}

			foreach (var argumentName in argumentsTree.Keys)
			{
				var parameter = default(ParameterInfo);
				var parameterIndex = 0;
				if (HasDigitsOnly(argumentName))
				{
					parameterIndex = int.Parse(argumentName, Constants.DefaultFormatProvider) + argumentOffset;
					if (parameterIndex >= this.parameters.Length && !this.HasParamsArray)
						return false; // position out of range

					parameter = this.parameters[Math.Min(parameterIndex, this.parameters.Length - 1)];

					if (argumentsTree.ContainsKey(parameter.Name ?? string.Empty))
						return false; // positional intersects named
				}
				else
				{
					if (!this.parametersByName.TryGetValue(argumentName, out parameter))
						return false; // parameter is not found

					parameterIndex = parameter.Position;

					if (parameterIndex < argumentOffset)
						return false; // named argument can't be bound to the receiver of an extension method
				}

				// element of 'params' array
				if (parameterIndex >= paramsArrayIndex && HasDigitsOnly(argumentName))
				{
					if (!TryBindParamsArgument(argumentsTree[argumentName], bindingContext, parameter.ParameterType, paramsArrayElements.Length == 1,
							out var paramsArgument, out var isElement, out var paramsArgumentQuality))
						return false;

					parametersQuality += paramsArgumentQuality;
					if (isElement)
					{
						var elementIndex = parameterIndex - paramsArrayIndex;
						if (elementIndex >= paramsArrayElements.Length)
							return false; // positions are not sequential

						isExpandedCall = true;
						paramsArrayElements[elementIndex] = paramsArgument;
					}
					else
					{
						if (arguments == null) arguments = new Expression[this.parameters.Length];
						arguments[parameterIndex] = paramsArgument;
					}

					continue;
				}

				var expectedType = TypeDescription.GetTypeDescription(parameter.ParameterType);
				if (!AnyBinder.TryBindInNewScope(argumentsTree[argumentName], bindingContext, expectedType, out var argValue, out _))
					return false;

				Debug.Assert(argValue != null, "argValue != null");

				if (!ExpressionUtils.TryCoerceType(ref argValue, expectedType, out var quality) || quality <= 0)
					return false; // failed to bind parameter

				parametersQuality += quality; // casted
				if (arguments == null) arguments = new Expression[this.parameters.Length];
				arguments[parameterIndex] = argValue;
			}

			if (this.parameters.Length > 0)
			{
				if (arguments == null) arguments = new Expression[this.parameters.Length];
				if (this.HasParamsArray && arguments[paramsArrayIndex] == null)
				{
					if (Array.IndexOf(paramsArrayElements, null) >= 0)
						return false; // positions are not sequential

					isExpandedCall = true;
					arguments[paramsArrayIndex] = Expression.NewArrayInit(this.parameters[paramsArrayIndex].ParameterType.GetElementType(), paramsArrayElements);
				}

				for (var i = 0; i < arguments.Length; i++)
				{
					if (arguments[i] != null) continue;

					var parameter = this.parameters[i];
					if (!parameter.IsOptional)
						return false; // missing required parameter

					arguments[i] = GetDefaultValueExpression(parameter);
					parametersQuality += TypeConversion.QUALITY_SAME_TYPE;
				}

				if (isExpandedCall)
				{
					// average quality of actual arguments, the more arguments are packed into the array the lower the quality
					var argumentsCount = paramsArrayIndex + paramsArrayElements.Length;
					var packedArgumentsPart = argumentsCount > 0 ? (float)paramsArrayElements.Length / argumentsCount : 0.0f;
					expressionQuality = (argumentsCount > 0 ? parametersQuality / argumentsCount : QUALITY_EXACT_MATCH) -
						QUALITY_PARAMS_ARRAY_PENALTY * (1.0f + packedArgumentsPart);
				}
				else
					expressionQuality = parametersQuality / this.parameters.Length;
			}
			else
				expressionQuality = QUALITY_EXACT_MATCH;

			if (this.member is MethodInfo)
			{
				if (this.IsStatic)
					expression = Expression.Call(this, arguments);
				else if (this.Name == Constants.DELEGATE_INVOKE_NAME && this.DeclaringType.IsDelegate)
					expression = Expression.Invoke(target, arguments);
				else
					expression = Expression.Call(target, this, arguments);
				return true;
			}

			if (this.member is ConstructorInfo constructorInfo)
			{
				expression = Expression.New(constructorInfo, arguments);
				return true;
			}

			if (this.member is PropertyInfo)
			{
				if (this.IsStatic)
					expression = Expression.Call(this, arguments);
				else
					expression = Expression.Call(target, this, arguments);
				return true;
			}

			expressionQuality = QUALITY_INCOMPATIBLE;
			return false;
		}

		private Expression[] CreateParamsArrayElements(ArgumentsTree argumentsTree, int firstElementPosition)
		{
			var count = 0;
			foreach (var argumentName in argumentsTree.Keys)
			{
				if (HasDigitsOnly(argumentName) && int.Parse(argumentName, Constants.DefaultFormatProvider) >= firstElementPosition)
					count++;
			}

			return count == 0 ? ArrayUtils.Empty<Expression>() : new Expression[count];
		}
		/// <summary>
		///     Binds an argument passed in place of 'params' array: the array itself (normal form of a call) or one of its elements (expanded form).
		/// </summary>
		private static bool TryBindParamsArgument
		(
			SyntaxTreeNode argumentNode,
			BindingContext bindingContext,
			Type arrayType,
			bool allowArray,
			out Expression argument,
			out bool isElement,
			out float quality
		)
		{
			var elementType = TypeDescription.GetTypeDescription(arrayType.GetElementType());

			isElement = false;
			quality = TypeConversion.QUALITY_NO_CONVERSION;

			// normal form is preferred over expanded: a single array or null is passed as is
			if (allowArray && AnyBinder.TryBindInNewScope(argumentNode, bindingContext, TypeDescription.GetTypeDescription(arrayType), out argument, out _))
			{
				var arrayValue = argument;
				if (ExpressionUtils.TryCoerceType(ref arrayValue, arrayType, out quality) && quality > TypeConversion.QUALITY_NO_CONVERSION)
				{
					argument = arrayValue;
					return true;
				}

				// reuse bound argument, binding it again on each level of nested calls takes exponential time
				isElement = true;
				if (TryCoerceElement(ref argument, elementType, out quality))
					return true;
			}

			isElement = true;
			return AnyBinder.TryBindInNewScope(argumentNode, bindingContext, elementType, out argument, out _) &&
				TryCoerceElement(ref argument, elementType, out quality);
		}
		private static bool TryCoerceElement(ref Expression element, TypeDescription elementType, out float quality)
		{
			return ExpressionUtils.TryCoerceType(ref element, elementType, out quality) && quality > TypeConversion.QUALITY_NO_CONVERSION;
		}
		private static Expression GetDefaultValueExpression(ParameterInfo parameter)
		{
			var parameterType = TypeDescription.GetTypeDescription(parameter.ParameterType);
			var defaultValue = default(object);
			try
			{
				defaultValue = parameter.HasDefaultValue ? parameter.DefaultValue : null;
			}
			catch (FormatException)
			{
				// .NET Framework can't read 'default(T)' of structures e.g. DateTime
			}

			if (defaultValue == null || parameter.ParameterType.IsByRef)
				return parameterType.DefaultExpression; // no declared value, 'null' or 'default(T)'

			var valueType = parameterType.IsNullable ? parameterType.UnderlyingType : parameterType;
			if (valueType.IsEnum)
				defaultValue = Enum.ToObject(valueType, defaultValue); // could be stored as a number

			return Expression.Constant(defaultValue, parameter.ParameterType);
		}
		private static bool IsParamsArray(ParameterInfo[] parameters)
		{
			if (parameters.Length == 0)
				return false;

			var parameter = parameters[parameters.Length - 1];
			return parameter.ParameterType.IsArray &&
				parameter.ParameterType.GetArrayRank() == 1 &&
				parameter.GetCustomAttributes(typeof(ParamArrayAttribute), true).Any();
		}
		private static bool HasDigitsOnly(string argName)
		{
			foreach (var @char in argName)
			{
				if (!char.IsDigit(@char))
					return false;
			}

			return true;
		}
		private static string GetParameterName(ParameterInfo parameter)
		{
			if (parameter == null) throw new ArgumentNullException(nameof(parameter));

			var name = parameter.Name;
			if (string.IsNullOrEmpty(name))
				name = parameter.Member.Name + "_" + parameter.Position;
			return name;
		}

		public override bool Equals(object obj)
		{
			if (obj is MemberDescription memberDescription)
				return this.Equals(memberDescription);
			if (obj is MemberInfo memberInfo)
				return this.Equals(memberInfo);

			return false;
		}
		public override int GetHashCode()
		{
			return this.hashCode;
		}

		public static implicit operator MemberInfo(MemberDescription memberDescription)
		{
			if (memberDescription == null) return null;

			return memberDescription.member;
		}
		public static implicit operator MethodInfo(MemberDescription memberDescription)
		{
			if (memberDescription == null) return null;

			if (!memberDescription.IsMethod)
			{
				if (memberDescription.GetAccessor != null)
					return (MethodInfo)memberDescription.GetAccessor.member;

				throw new InvalidOperationException(string.Format(Resources.EXCEPTION_BIND_MEMBERISNOTMETHOD, memberDescription.Name,
					memberDescription.DeclaringType));
			}

			return (MethodInfo)memberDescription.member;
		}

		public static bool operator ==(MemberDescription member1, MemberDescription member2)
		{
			if (ReferenceEquals(member1, member2)) return true;
			if (ReferenceEquals(member1, null) || ReferenceEquals(member2, null)) return false;

			return member1.Equals(member2);
		}
		public static bool operator !=(MemberDescription type1, MemberDescription type2)
		{
			return !(type1 == type2);
		}

		public override string ToString()
		{
			return this.member.ToString();
		}
		public int CompareTo(MemberDescription other)
		{
			if (other == null) return 1;

			var cmp = other.GetParametersCount().CompareTo(this.GetParametersCount());
			return cmp != 0 ? cmp : string.CompareOrdinal(this.Name, other.Name);
		}
		public bool Equals(MemberDescription other)
		{
			if (other == null) return false;

			return this.member.Equals(other.member);
		}
		public bool Equals(MemberInfo other)
		{
			if (other == null) return false;

			return this.member.Equals(other);
		}
	}
}
