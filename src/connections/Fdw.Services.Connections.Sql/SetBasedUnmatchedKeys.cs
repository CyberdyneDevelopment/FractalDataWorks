using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sql;

/// <summary>What every SQL kind's bulk update and delete read of a command that reports its unmatched keys (FDW-4988).</summary>
public static class SetBasedUnmatchedKeys
{
    /// <summary>Reads how many unmatched keys a command asks for: none when it does not report them, a refusal when it asks for fewer than none.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The sample size, <see langword="null"/> for a command that does not report, or the refusal.</returns>
    [ReturnsResultCodes(62027)]
    public static Result<int?> SampleOf<TOwner>(IDataCommand command, ILogger<TOwner> logger)
    {
        if (command is not IReportsUnmatchedKeys { UnmatchedKeySample: { } sample })
            return Result<int?>.NoValue();
        return sample < 0
            ? Failure.From(CommandOptionsLog<TOwner>.UnmatchedKeySampleNegative(logger, command.CommandType, sample))
            : Result<int?>.Succeeded(sample);
    }
}
