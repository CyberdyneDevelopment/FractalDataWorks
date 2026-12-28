using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Services.Configuration;

/// <summary>
/// Gives the reason a domain provider is not limited to a tenant under a system context (FDW-10949).
/// </summary>
/// <remarks>
/// A provider whose table has a <c>TenantId</c> column declares this or <see cref="IConfigurationTableCarriesTenant"/>, never both.
/// The attribute changes nothing at run time.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class NotLimitedToTenantAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotLimitedToTenantAttribute"/> class.
    /// </summary>
    /// <param name="reason">Why the provider is not limited.</param>
    public NotLimitedToTenantAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>
    /// Gets why the provider is not limited.
    /// </summary>
    public string Reason { get; }
}
