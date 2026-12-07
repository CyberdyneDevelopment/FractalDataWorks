namespace Fdw.Results;

/// <summary>The code-based failure with no logger parameter: the overload FDW083 refuses (stand-in for Fdw.Results.GenericResult, FDW-9054).</summary>
internal static class GenericResult
{
    internal static object Failure(IResultCode code) => code;
}
