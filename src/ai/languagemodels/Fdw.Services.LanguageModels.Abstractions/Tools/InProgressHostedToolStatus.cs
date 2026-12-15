using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>The call is still running: a later activity of the same call follows.</summary>
[TypeOption(typeof(HostedToolStatuses), "InProgress")]
[ExcludeFromCodeCoverage]
public sealed class InProgressHostedToolStatus : HostedToolStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="InProgressHostedToolStatus"/> class.</summary>
    public InProgressHostedToolStatus() : base("InProgress", false, false)
    {
    }
}
