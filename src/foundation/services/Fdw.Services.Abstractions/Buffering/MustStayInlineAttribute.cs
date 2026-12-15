using System;

namespace Fdw.Services.Buffering;

/// <summary>
/// Marks an interface whose calls must be made while their caller waits, with why (FDW-9639). Analyzer FDW085 refuses <see cref="BufferedAttribute"/>
/// on it, and on any interface that extends it.
/// </summary>
/// <remarks>An interface carries one for each reason it must stay inline.</remarks>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = true, Inherited = false)]
public sealed class MustStayInlineAttribute : Attribute
{
    /// <summary>Initializes a new instance of the <see cref="MustStayInlineAttribute"/> class.</summary>
    /// <param name="reason">Why a call must be made while its caller waits.</param>
    public MustStayInlineAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>Gets why a call must be made while its caller waits.</summary>
    public string Reason { get; }
}
