using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fdw.LogOwners;

/// <summary>The text changes of one pass over a solution. Two changes of the same place are one.</summary>
internal sealed class DocumentEdits
{
    private readonly Dictionary<DocumentId, Dictionary<TextSpan, string>> _changes = [];

    /// <summary>Gets how many places change.</summary>
    public int Count => _changes.Values.Sum(changes => changes.Count);

    /// <summary>Writes <paramref name="text"/> at <paramref name="position"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="position">Where.</param>
    /// <param name="text">The text.</param>
    public void Insert(DocumentId document, int position, string text) => Replace(document, new TextSpan(position, 0), text);

    /// <summary>Writes <paramref name="text"/> over <paramref name="span"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="span">What it replaces.</param>
    /// <param name="text">The text.</param>
    public void Replace(DocumentId document, TextSpan span, string text)
    {
        if (!_changes.TryGetValue(document, out var changes))
        {
            _changes.Add(document, changes = []);
        }

        changes[span] = text;
    }

    /// <summary>Applies the changes.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed solution.</returns>
    public async Task<Solution> Apply(Solution solution, CancellationToken cancellationToken)
    {
        foreach (var (id, changes) in _changes)
        {
            var text = await solution.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false);
            solution = solution.WithDocumentText(id, text.WithChanges(changes.OrderBy(change => change.Key).Select(change => new TextChange(change.Key, change.Value))));
        }

        return solution;
    }
}
