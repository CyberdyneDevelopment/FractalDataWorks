using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Testing.Results.Abstractions.ResultFormatOptions;

namespace Fdw.Testing.Results.ResultFormatOptions;

/// <summary>
/// The kinds of result file a run's scenario results are read from (FDW-9685, from TechCom's TC-1559). A runner states one with each run;
/// another format is another option here, read into the same scenarios and outcomes.
/// </summary>
[TypeCollection(typeof(ResultFormatBase), typeof(IResultFormat), typeof(ResultFormats))]
[ExcludeFromCodeCoverage]
public abstract partial class ResultFormats : TypeCollectionBase<ResultFormatBase, IResultFormat>
{
}
