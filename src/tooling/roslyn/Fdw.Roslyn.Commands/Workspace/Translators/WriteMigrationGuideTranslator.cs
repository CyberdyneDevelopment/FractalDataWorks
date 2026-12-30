#pragma warning disable CA1305 // Specify IFormatProvider - workspace commands use invariant strings

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Logging;
using Fdw.Roslyn.Commands.Workspace.Commands;
using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Workspace.Translators;

/// <summary>
/// Translator for writing the session's change ledger to a migration-guide markdown file.
/// </summary>
[TypeOption(typeof(RoslynCommandTranslators), "WriteMigrationGuide")]
public sealed class WriteMigrationGuideTranslator
    : RoslynCommandTranslatorBase<WriteMigrationGuideCommand, QueryResult<MigrationGuideResult>>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WriteMigrationGuideTranslator"/> class.
    /// </summary>
    public WriteMigrationGuideTranslator()
        : base("WriteMigrationGuideTranslator", "Translates write migration guide commands")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<QueryResult<MigrationGuideResult>>> Translate(
        WriteMigrationGuideCommand command,
        Solution solution,
        CancellationToken cancellationToken = default)
    {
        if (command.Ledger is null)
        {
            return Failure.From(RoslynResultCodes.ByName("LedgerNotAvailable"), Logger);
        }

        if (string.IsNullOrWhiteSpace(command.OutputPath))
        {
            return Failure.From(RoslynResultCodes.ByName("OutputPathRequired"), Logger);
        }

        WriteMigrationGuideTranslatorLog<RoslynCommandTranslatorBase>.Writing(Logger, command.OutputPath);

        var solutionName = solution.FilePath is null
            ? null
            : Path.GetFileNameWithoutExtension(solution.FilePath);

        var outputPath = command.OutputPath;
        if (!Path.IsPathRooted(outputPath))
        {
            var solutionDirectory = solution.FilePath is null ? null : Path.GetDirectoryName(solution.FilePath);
            if (string.IsNullOrEmpty(solutionDirectory))
            {
                return Failure.From(RoslynResultCodes.ByName("RelativeOutputPathNeedsSolutionPath"), Logger,
                    ResultDetails.Create().With("OutputPath", command.OutputPath));
            }

            outputPath = Path.GetFullPath(Path.Combine(solutionDirectory!, outputPath));
        }

        var writeResult = await command.Ledger
            .WriteMarkdown(outputPath, solutionName, command.Overwrite, command.SectionTitle, cancellationToken)
            .ConfigureAwait(false);

        if (!writeResult.HasSucceeded(out var write) || write is null)
        {
            WriteMigrationGuideTranslatorLog<RoslynCommandTranslatorBase>.WriteFailed(Logger, outputPath);
            return writeResult.PassUp<QueryResult<MigrationGuideResult>>();
        }

        var result = new QueryResult<MigrationGuideResult>(
            $"Migration guide written to '{command.OutputPath}' with {write.EntryCount} entries",
            write);

        WriteMigrationGuideTranslatorLog<RoslynCommandTranslatorBase>.Written(Logger, command.OutputPath, write.EntryCount);

        return Result<QueryResult<MigrationGuideResult>>.Succeeded(result);
    }
}
