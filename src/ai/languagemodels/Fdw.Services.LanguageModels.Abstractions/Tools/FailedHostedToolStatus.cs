using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>The call ended without what it was asked for: it has no result to count or keep.</summary>
[TypeOption(typeof(HostedToolStatuses), "Failed")]
[ExcludeFromCodeCoverage]
public sealed class FailedHostedToolStatus : HostedToolStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="FailedHostedToolStatus"/> class.</summary>
    public FailedHostedToolStatus() : base("Failed", true, false)
    {
    }
}
