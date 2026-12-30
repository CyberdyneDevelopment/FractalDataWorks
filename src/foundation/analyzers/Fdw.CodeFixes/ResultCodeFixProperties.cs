namespace Fdw.CodeFixes;

/// <summary>
/// The names of the properties FDW064, FDW065 and FDW066 attach to a diagnostic, and their values, as the analyzers write them
/// (FDW-5478).
/// </summary>
/// <remarks>
/// Why a copy: this project does not reference the analyzer project, so the names are repeated from its
/// <c>ResultCodeProperties</c>. The fix tests run the analyzers and the fix together, so a name that drifts fails them.
/// </remarks>
internal static class ResultCodeFixProperties
{
    public const string Missing = "Missing";

    public const string Carried = "Carried";

    public const string BlockerAssemblies = "BlockerAssemblies";

    public const string Region = "Region";

    public const string Received = "Received";

    public const string ResultArgument = "ResultArgument";

    public const string Dispatch = "Dispatch";

    public const string ContextMessage = "ContextMessage";

    public const string ReceivedHasValue = "ReceivedHasValue";

    public const string Unhandled = "Unhandled";

    // Set by the solver on a solved FDW066 diagnostic: the names of the parameters to declare in [ReturnsCodesOfArgument], joined by ';' (FDW-5881).
    public const string Arguments = "Arguments";

    // Set by the solver on a solved FDW066 diagnostic whose list the editor writes on the member's type, not on the member (FDW-5806).
    public const string TypeLevel = "TypeLevel";
}
