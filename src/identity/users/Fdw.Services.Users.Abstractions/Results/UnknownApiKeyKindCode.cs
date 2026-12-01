using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Users.Results;

/// <summary>
/// The requested API key kind is no <c>ApiKeyKinds</c> option. The kinds authenticate as different
/// principals, so none is assumed for an unrecognised name.
/// </summary>
[TypeOption(typeof(UserResultCodes), "UnknownApiKeyKind", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class UnknownApiKeyKindCode : UserResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UnknownApiKeyKindCode"/> class.
    /// </summary>
    public UnknownApiKeyKindCode()
        : base(20001, "UnknownApiKeyKind",
            ResultSeverities.ByName("Error"),
            "The API key kind is not one this host holds.",
            isRetryable: false)
    {
    }
}
