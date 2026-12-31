using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// Declares that a method keeps every refusal it answers and answers it again where it is read later, so a caller that cannot return the
/// result may leave it unread (FDW-8872).
/// </summary>
/// <remarks>
/// <para>
/// Why a declaration: a domain configuration provider attaches its implementations inside the DI factory that builds it, where nothing can
/// return the attach's result. Its <c>Register</c> records each refusal, and the start check (<c>DomainAttachments.Check</c>, FDW-8314) builds
/// every declared provider and stops the host with the first refusal it recorded. The refusal is not lost; it is answered at start.
/// </para>
/// <para>
/// FDW012 does not report a call to such a method whose result is discarded. Nothing else is assumed: where the caller can return the
/// result (a phase body that answers a result), it still passes it up.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class RefusalKeptAttribute : Attribute
{
}
