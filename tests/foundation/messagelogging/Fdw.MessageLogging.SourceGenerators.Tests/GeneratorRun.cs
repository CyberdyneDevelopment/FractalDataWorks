using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>
/// What one generator run produced: its diagnostics, its generated sources and the compilation after generation.
/// </summary>
internal sealed record GeneratorRun(
    ImmutableArray<Diagnostic> Diagnostics,
    ImmutableArray<GeneratedSourceResult> GeneratedSources,
    Compilation Compilation)
{
    /// <summary>The generator's diagnostics with the given id.</summary>
    public IReadOnlyList<Diagnostic> WithId(string id) =>
        Diagnostics.Where(d => string.Equals(d.Id, id, StringComparison.Ordinal)).ToList();

    /// <summary>The text of everything the generator emitted, or an empty text when it emitted nothing.</summary>
    public string EmittedText => string.Concat(GeneratedSources.Select(s => s.SourceText.ToString()));
}
