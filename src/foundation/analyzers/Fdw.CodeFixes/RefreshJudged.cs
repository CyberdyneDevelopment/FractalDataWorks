using System.Collections.Generic;

namespace Fdw.CodeFixes;

/// <summary>What the refresh decided for one method: how it is reported, and the lines to rewrite when it is rewritten (FDW-6097).</summary>
internal sealed class RefreshJudged(ResultCodeRefreshMember member, List<RefreshRewrite> rewrites)
{
    /// <summary>Gets how the member is reported.</summary>
    public ResultCodeRefreshMember Member { get; } = member;

    /// <summary>Gets the lines to rewrite; none unless the member is rewritten.</summary>
    public List<RefreshRewrite> Rewrites { get; } = rewrites;
}
