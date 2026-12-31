using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// One field has two stored keys.
/// </summary>
[TypeOption(typeof(DataSetKeyResultCodes), "KeyStatedTwice", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class KeyStatedTwiceCode : DataSetKeyResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="KeyStatedTwiceCode"/> class.
    /// </summary>
    public KeyStatedTwiceCode()
        : base(20002, "KeyStatedTwice",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' save rejected: it states two keys for field '{field}'",
            isRetryable: false)
    {
    }
}
