namespace Fdw.Analyzers;

/// <summary>
/// The names of the properties FDW064, FDW065 and FDW066 attach to a diagnostic for the code fix, and their values (FDW-5478).
/// </summary>
/// <remarks>
/// <para>
/// Why properties and not a recomputation in the fix: the fix runs in the IDE and in Fix All with no more than the diagnostic and the
/// document, and the codes a dispatch carries are worked out from symbols of other assemblies by the analyzer. The analyzer states
/// them; the fix writes them. A property that is absent means the analyzer could not work the value out, and the fix then does not
/// offer the edit that needs it, as it never writes a made-up list.
/// </para>
/// <para>
/// The code fix project does not reference this one, so it repeats these names in <c>ResultCodeFixProperties</c>; the fix tests
/// run an analyzer and the fix together and fail if the two drift.
/// </para>
/// </remarks>
internal static class ResultCodeProperties
{
    /// <summary>The codes the method returns that its own list lacks, as <see cref="ResultCodeSet.ToText"/> writes them.</summary>
    public const string Missing = "Missing";

    /// <summary>The codes the method returns, for a method that declares none, written the same way; the empty string for no failure code.</summary>
    public const string Carried = "Carried";

    /// <summary>
    /// What stopped FDW066 from working out the codes a method returns, as phrases that complete "it ...", joined by "; ": the shape of a
    /// return it does not follow, or the method it calls that declares no list. Present exactly when <see cref="Carried"/> is not.
    /// </summary>
    public const string Blocker = "Blocker";

    /// <summary>
    /// The simple names of the assemblies of the callees that declare no list and so stopped FDW066, joined by ";" and sorted (FDW-5671).
    /// A run of the fix over more than one project reads this, not the text of <see cref="Blocker"/>, to know which projects the run must
    /// include. Present only when at least one such callee is the reason.
    /// </summary>
    public const string BlockerAssemblies = "BlockerAssemblies";

    /// <summary>The kind of failure branch the dispatch replaces: <see cref="Then"/>, <see cref="Else"/>, <see cref="Arm"/> or <see cref="Tail"/>.</summary>
    public const string Region = "Region";

    /// <summary>The name of the received result, as the code writes it.</summary>
    public const string Received = "Received";

    /// <summary>The type argument of the result the method returns, written as it can be written at the site (<c>int</c>, <c>object</c>).</summary>
    public const string ResultArgument = "ResultArgument";

    /// <summary>The codes a dispatch of the received result carries, so a method that has no list yet can be given one that holds them.</summary>
    public const string Dispatch = "Dispatch";

    /// <summary>
    /// The value <c>true</c> when the expression the dispatch replaces is <c>Failure.From(message)</c> of one message, which
    /// the dispatch keeps as its context message.
    /// </summary>
    public const string ContextMessage = "ContextMessage";

    /// <summary>
    /// Present, as <c>true</c>, when the received result is a union <c>Result&lt;T&gt;</c>: Process takes a <c>Result</c>, so the dispatch hands
    /// it over as <c>WithoutValue()</c> (FDW-8863).
    /// </summary>
    public const string ReceivedHasValue = "ReceivedHasValue";

    /// <summary>The failure codes of the received result that no option of the collection handles.</summary>
    public const string Unhandled = "Unhandled";

    /// <summary>The failure branch is the then-branch of an <c>if</c>.</summary>
    public const string Then = "then";

    /// <summary>The failure branch is the else-branch of an <c>if</c>.</summary>
    public const string Else = "else";

    /// <summary>The failure branch is an arm of a conditional expression.</summary>
    public const string Arm = "arm";

    /// <summary>The failure branch is the return that follows an <c>if</c> that returns on success.</summary>
    public const string Tail = "tail";
}
