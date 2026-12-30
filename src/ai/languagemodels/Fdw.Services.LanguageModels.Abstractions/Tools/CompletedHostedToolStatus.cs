using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>The call ended with what it was asked for: its result is there to count and keep.</summary>
[TypeOption(typeof(HostedToolStatuses), "Completed")]
[ExcludeFromCodeCoverage]
public sealed class CompletedHostedToolStatus : HostedToolStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="CompletedHostedToolStatus"/> class.</summary>
    public CompletedHostedToolStatus() : base("Completed", true, true)
    {
    }
}
