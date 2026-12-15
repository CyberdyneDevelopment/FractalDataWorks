using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>The setting that lets a platform administrator write a system-owned description is not true or false, or none is stated or declared (FDW-8411). Nothing is written: a bad value is never read as false.</summary>
[TypeOption(typeof(DescriptionsResultCodes), "SystemOwnedAdministrationInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SystemOwnedAdministrationInvalidCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="SystemOwnedAdministrationInvalidCode"/> class.</summary>
    public SystemOwnedAdministrationInvalidCode()
        : base(61404, "SystemOwnedAdministrationInvalid",
            ResultSeverities.ByName("Error"),
            "The setting {setting} must be true or false, and it is '{value}'",
            isRetryable: false)
    {
    }
}
