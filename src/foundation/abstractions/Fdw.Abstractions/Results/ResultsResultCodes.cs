using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// TypeCollection for the result codes of the results package (FDW-6060). Codes use categorized catalog numbers (prefix "RESULTS";
/// Code == "RESULTS-{number}", Id == EventId == number). The cancelled code is reached as <c>ResultsResultCodes.ByName("Cancelled")</c>.
/// </summary>
[TypeCollection(typeof(ResultsResultCodeBase), typeof(IResultCode), typeof(ResultsResultCodes))]
[ExcludeFromCodeCoverage]
public abstract partial class ResultsResultCodes : TypeCollectionBase<ResultsResultCodeBase, IResultCode>
{
}
