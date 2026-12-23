using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Io.Cucumber.Messages.Types;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Binds each step of a pickle to its keyword (FDW-9686). A word no keyword reads is not guessed: the step is Undefined and says so. A
/// conjunction takes the keyword of the step before it, across the Background into the scenario, as Cucumber gives it the role of that step.
/// </summary>
internal static class DataTestPickleBinder
{
    /// <summary>Binds a pickle's steps.</summary>
    /// <param name="vocabulary">The keywords.</param>
    /// <param name="pickle">The Cucumber pickle.</param>
    /// <param name="steps">The document's steps by id, for the keyword each pickle step was written with.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The pickle, each step bound or Undefined.</returns>
    public static DataTestPickle Bind(DataTestVocabulary vocabulary, Pickle pickle, Dictionary<string, Step> steps, ILogger logger)
    {
        var bound = new List<DataTestPickleStep>();
        IDataTestKeyword? previous = null;
        foreach (var pickleStep in pickle.Steps)
        {
            var written = steps[pickleStep.AstNodeIds[0]];
            var word = written.Keyword.Trim();
            var line = written.Location.Line;
            if (!vocabulary.TryGetKeyword(pickle.Language, word, out var keyword))
            {
                previous = null;
                bound.Add(DataTestPickleStep.Undefined(pickleStep, word, line, keyword: null, DataTestReaderLog.NoKeywordReads(logger, word, pickle.Language)));
                continue;
            }

            if (!keyword.Role.TakesPredecessorKeyword) previous = keyword;
            bound.Add(previous is null
                ? DataTestPickleStep.Undefined(pickleStep, word, line, keyword: null, DataTestReaderLog.NoPredecessor(logger, word))
                : Read(previous, pickleStep, word, line, logger));
        }

        return new DataTestPickle(pickle, bound);
    }

    private static DataTestPickleStep Read(IDataTestKeyword keyword, PickleStep pickleStep, string word, long line, ILogger logger)
    {
        var parsed = keyword.Parse(new DataTestStepText(pickleStep.Text, Table(pickleStep), pickleStep.Argument?.DocString?.Content), logger);
        return parsed.IsFailure
            ? DataTestPickleStep.Undefined(pickleStep, word, line, keyword, parsed.FailureReason())
            : DataTestPickleStep.Bound(pickleStep, word, line, keyword, parsed.Value!);
    }

    private static DataTestTable? Table(PickleStep pickleStep)
        => pickleStep.Argument?.DataTable is { } table
            ? new DataTestTable([.. table.Rows.Select<PickleTableRow, IReadOnlyList<string>>(row => [.. row.Cells.Select(cell => cell.Value)])])
            : null;
}
