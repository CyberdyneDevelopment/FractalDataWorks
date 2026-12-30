using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>
/// Base class for the options of <see cref="HostedToolStatuses"/>: where a call of a tool the provider runs itself stands.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class HostedToolStatusBase : TypeOptionBase<HostedToolStatusBase>, IHostedToolStatus
{
    /// <summary>Initializes a new instance of the <see cref="HostedToolStatusBase"/> class.</summary>
    /// <param name="name">The name of the option.</param>
    /// <param name="hasEnded">Whether the call has ended.</param>
    /// <param name="succeeded">Whether the call ended with what it was asked for.</param>
    protected HostedToolStatusBase(string name, bool hasEnded, bool succeeded) : base(name)
    {
        HasEnded = hasEnded;
        Succeeded = succeeded;
    }

    /// <inheritdoc />
    public bool HasEnded { get; }

    /// <inheritdoc />
    public bool Succeeded { get; }
}
