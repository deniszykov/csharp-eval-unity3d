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
using System.Reflection;

namespace GameDevWare.Dynamic.Expressions
{
	/// <summary>
	///     Optional companion of <see cref="ITypeResolver" /> which gives expressions access to non-public members.
	///     A type resolver which doesn't implement it makes only public members available to expressions.
	/// </summary>
	public interface IMemberAccessResolver
	{
		/// <summary>
		///     Checks if expression can use specified non-public member. It is not called for public members.
		/// </summary>
		/// <param name="member">
		///     Non-public field, method or property. Not null. For a public property with non-public accessor, it is the accessor method.
		/// </param>
		/// <returns>True if member is accessible. Overwise false.</returns>
		bool IsNonPublicMemberAccessible(MemberInfo member);
	}
}
