using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Roslyn.Commands.Search.Logging;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Roslyn.Commands.Search.Translators;

/// <summary>
/// Resolves a type-name input (fully qualified or simple) to an
/// <see cref="INamedTypeSymbol"/> by walking the solution's compilations.
/// </summary>
internal static class FamilyTypeResolver
{
    /// <summary>
    /// Resolves a type by name. Tries fully-qualified metadata-name first
    /// against every compilation, then falls back to a simple-name search.
    /// </summary>
    /// <param name="typeName">Fully qualified or simple type name.</param>
    /// <param name="solution">The solution to search.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <param name="logger">Optional logger; defaults to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>The type, or null when no compilation declares it.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled; RoslynCommandHandler returns it as a cancelled result, never as a type that
    /// was not found (FDW-6066).</exception>
    public static async Task<INamedTypeSymbol?> Resolve(
        string typeName,
        Solution solution,
        CancellationToken cancellationToken,
        ILogger<Abstractions.RoslynCommandTranslatorBase>? logger = null)
    {
        var log = logger ?? NullLogger<Abstractions.RoslynCommandTranslatorBase>.Instance;
        FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.ResolveStart(log, typeName);

        // 1) fully-qualified attempt
        foreach (var project in solution.Projects)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.Cancelled(log, typeName);
                throw new OperationCanceledException(cancellationToken);
            }

            FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.FqnAttempt(log, project.Name, typeName);

            var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
            if (compilation is null)
                continue;

            var direct = compilation.GetTypeByMetadataName(typeName);
            if (direct is not null)
            {
                FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.FqnHit(log, project.Name, typeName);
                return direct;
            }
        }

        // 2) simple-name fallback
        var simpleName = typeName.Contains('.', System.StringComparison.Ordinal) ? typeName.Substring(typeName.AsSpan().LastIndexOf('.') + 1) : typeName;
        FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.SimpleNameFallback(log, simpleName);

        foreach (var project in solution.Projects)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.Cancelled(log, typeName);
                throw new OperationCanceledException(cancellationToken);
            }

            FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.SimpleNameAttempt(log, project.Name, simpleName);

            var declarations = await SymbolFinder.FindDeclarationsAsync(
                project, simpleName, ignoreCase: false, SymbolFilter.Type, cancellationToken).ConfigureAwait(false);

            var match = declarations.OfType<INamedTypeSymbol>().FirstOrDefault();
            if (match is not null)
            {
                FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.SimpleNameHit(log, project.Name, match.ToDisplayString());
                return match;
            }
        }

        FamilyTypeResolverLog<Abstractions.RoslynCommandTranslatorBase>.NotFound(log, typeName);
        return null;
    }
}
