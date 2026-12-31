using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Gives the rules the runner was told to run the warning severity wherever an editorconfig says otherwise (FDW-5794).
/// </summary>
/// <remarks>
/// Why a provider and not an editorconfig section: the rules ship disabled and an editorconfig can set them to none, so a run
/// that reads severity from it needs a worktree-only section. The runner is told the ids, so what it runs does not depend on a file the
/// worktree has to carry. Every other id gets what the workspace's own provider says. It is put over the built compilation
/// (<c>Compilation.WithOptions</c>): a workspace replaces the provider of a project's options when it builds the compilation.
/// </remarks>
internal sealed class ForcedSeverityProvider(SyntaxTreeOptionsProvider? inner, IReadOnlyCollection<string> ids) : SyntaxTreeOptionsProvider
{
    /// <inheritdoc/>
    public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) =>
        inner is null ? GeneratedKind.Unknown : inner.IsGenerated(tree, cancellationToken);

    /// <inheritdoc/>
    public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
    {
        if (Forced(diagnosticId))
        {
            severity = ReportDiagnostic.Warn;
            return true;
        }

        if (inner is not null)
        {
            return inner.TryGetDiagnosticValue(tree, diagnosticId, cancellationToken, out severity);
        }

        severity = ReportDiagnostic.Default;
        return false;
    }

    /// <inheritdoc/>
    public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
    {
        if (Forced(diagnosticId))
        {
            severity = ReportDiagnostic.Warn;
            return true;
        }

        if (inner is not null)
        {
            return inner.TryGetGlobalDiagnosticValue(diagnosticId, cancellationToken, out severity);
        }

        severity = ReportDiagnostic.Default;
        return false;
    }

    private bool Forced(string diagnosticId)
    {
        foreach (var id in ids)
        {
            if (string.Equals(id, diagnosticId, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
