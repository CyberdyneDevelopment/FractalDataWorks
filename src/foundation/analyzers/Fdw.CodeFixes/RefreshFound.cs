using System.Collections.Generic;

namespace Fdw.CodeFixes;

/// <summary>What the refresh found to look at (FDW-6097).</summary>
internal sealed class RefreshFound(List<RefreshCandidate> methods, List<ResultCodeRefreshMember> types)
{
    /// <summary>Gets the methods whose own exact list names a moved number.</summary>
    public List<RefreshCandidate> Methods { get; } = methods;

    /// <summary>Gets the lists on a type that name a moved number; the refresh rewrites none of them, so each is already left for a person.</summary>
    public List<ResultCodeRefreshMember> Types { get; } = types;
}
