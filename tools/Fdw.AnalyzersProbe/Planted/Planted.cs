using Fdw.Results;

namespace Fdw.AnalyzersProbe;

/// <summary>
/// The planted violation of the probe (FDW-9054): a failure made from a result code with no logger and no MessageLogging call about it, in a
/// project that states FDW_RequireFailureLogger=true. FDW083 reports it, but only if the package's build props made the property visible to
/// the analyzer, so a build that fails on this file proves the analyzer is there and the property reached it.
/// </summary>
internal static class Planted
{
    internal static object Failed(IResultCode code) => GenericResult.Failure(code);
}
