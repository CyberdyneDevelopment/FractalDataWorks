using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A column pair of a data set's join states two columns of unlike types (FDW-8596): the join compares values that can never be equal, so the save is
/// refused, naming the join, the pair and both types. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "JoinColumnTypesUnlike", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class JoinColumnTypesUnlikeCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JoinColumnTypesUnlikeCode"/> class.
    /// </summary>
    public JoinColumnTypesUnlikeCode()
        : base(20050, "JoinColumnTypesUnlike",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' join {ordinal} ({left} with {right}) column pair {pair} joins columns of unlike types: '{leftField}' is {leftType} and '{rightField}' is {rightType}; each pair joins two columns of the same type",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
