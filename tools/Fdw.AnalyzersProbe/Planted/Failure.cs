namespace Fdw.Results;

/// <summary>The code-based failure with no logger parameter: the overload FDW083 refuses (stand-in for Fdw.Results.Failure, FDW-9054).</summary>
internal static class Failure
{
    internal static object From(IResultCode code) => code;
}
