using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Formatting;

namespace Fdw.CodeFixes;

/// <summary>
/// Formats what a fix wrote with the document's own line ending. A node left annotated for formatting is formatted after the fix returns, with the
/// configured line ending, which is the operating system's where none is configured.
/// </summary>
internal static class DocumentLineEnds
{
    /// <summary>Gives the document with <paramref name="root"/>, its annotated nodes formatted with the document's line ending.</summary>
    /// <param name="document">The document the fix changes.</param>
    /// <param name="root">Its new root.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The formatted document, with no node left to format.</returns>
    public static async Task<Document> Format(Document document, SyntaxNode root, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var options = await document.GetOptionsAsync(cancellationToken).ConfigureAwait(false);
        var formatted = await Formatter.FormatAsync(
            document.WithSyntaxRoot(root),
            Formatter.Annotation,
            options.WithChangedOption(
                FormattingOptions.NewLine,
                LanguageNames.CSharp,
                text.ToString().IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n"),
            cancellationToken).ConfigureAwait(false);

        return await formatted.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } written
            ? formatted.WithSyntaxRoot(written.ReplaceNodes(
                written.GetAnnotatedNodes(Formatter.Annotation),
                (_, node) => node.WithoutAnnotations(Formatter.Annotation)))
            : formatted;
    }
}
