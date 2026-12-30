using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A DateWindow evaluation states a window that is not well formed for its kind (FDW-9500): what each kind states is in the reason.</summary>
[TypeOption(typeof(OperationsResultCodes), "DateWindowInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DateWindowInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowInvalidCode"/> class.</summary>
    public DateWindowInvalidCode()
        : base(
            20026,
            "DateWindowInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': the window is not well formed: {Reason}",
            isRetryable: false)
    {
    }
}
