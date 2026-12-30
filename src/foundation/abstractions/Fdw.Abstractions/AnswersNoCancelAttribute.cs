using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// Declares that a method's result is never a cancel: it answers a success or a failure, whatever the caller's cancellation token says
/// (FDW-7831, shape 8).
/// </summary>
/// <remarks>
/// <para>
/// Why a declaration: no reading of a call can prove a result is never a cancel. A method that takes no token can still return one it
/// holds or makes. The method that runs to the end on purpose (a record of a change that has already taken effect runs on
/// <see cref="System.Threading.CancellationToken.None"/>, FDW-7895) states it, and a helper that only returns such a method's result
/// states it too.
/// </para>
/// <para>
/// FDW074 and FDW075 read the result of a call to such a method, held in a local the code never assigns again, as a success or a
/// failure only. So <c>if (audited.IsFailure) return Failure(..);</c> needs no cancel guard after it. Nothing else is assumed: a method
/// without the declaration is read as able to answer a cancel.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class AnswersNoCancelAttribute : Attribute
{
}
