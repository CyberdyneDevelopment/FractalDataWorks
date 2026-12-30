using System.Threading;
using System;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Builders;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections;

/// <summary>
/// The one way a command is translated: the operation rule and the date rule are asked, and only then is the translator called (FDW-6682, FDW-10370).
/// </summary>
/// <remarks>
/// Why one method that asks and translates (release manager, 2026-11-17): a route that asked the rule and then called the translator itself needed every
/// route to remember to ask, and a route added later could forget. Here the translation is passed in and is run only when the rule accepts, so there is
/// no way to get a native command from a translator through this type without the ask, and the ask cannot be made on its own. The date rule (<see cref="StoredFilterOffsets"/>) is asked of every command. A translator that states no
/// operations (<see cref="IStatesOperations"/>) is not asked, which is how the connection kinds that have not adopted the rule yet behave. The sync form is for the bulk routes,
/// which plan a write and are not async.
/// </remarks>
public static class TranslatorOperations
{
    /// <summary>
    /// Translates a command if the container's type states every operation the translator's command performs, and its filter compares no date that has a time zone
    /// offset with one that has none.
    /// </summary>
    /// <typeparam name="TNative">What the translation builds (a native command, or a plan).</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="translator">The translator, which may be wrapped (<c>SettingsBoundTranslator</c> states what its inner translator states).</param>
    /// <param name="command">The command.</param>
    /// <param name="container">The container the command runs against.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="translate">The translation, run only when the rules accept.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The translation, or the coded failure: the operation the container's type does not state, or the field whose dates cannot be compared.</returns>
    [ReturnsResultCodes(21005, 61148, 91010)]
    [ReturnsCodesOfArgument(nameof(translate))]
    public static Task<Result<TNative>> Translate<TNative, TOwner>(
        object translator, IGenericCommand command, IStorageContainer container, ILogger<TOwner> logger, Func<Task<Result<TNative>>> translate,
        CancellationToken cancellationToken = default)
        => Refusal(translator, command, container, logger) is { IsSuccess: false } refused
            ? Task.FromResult(refused.PassUp<TNative>())
            : translate().WaitAsync(cancellationToken);

    /// <summary>The sync form of <see cref="Translate{TNative, TOwner}(object, IGenericCommand, IStorageContainer, ILogger{TOwner}, Func{Task{Result{TNative}}}, CancellationToken)"/>, for a route that plans a write without awaiting.</summary>
    /// <typeparam name="TNative">What the translation builds.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="translator">The translator.</param>
    /// <param name="command">The command.</param>
    /// <param name="container">The container the command runs against.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="translate">The translation, run only when the rules accept.</param>
    /// <returns>The translation, or the coded failure.</returns>
    [ReturnsResultCodes(21005, 61148, 91010)]
    [ReturnsCodesOfArgument(nameof(translate))]
    public static Result<TNative> Translate<TNative, TOwner>(
        object translator, IGenericCommand command, IStorageContainer container, ILogger<TOwner> logger, Func<Result<TNative>> translate)
        => Refusal(translator, command, container, logger) is { IsSuccess: false } refused
            ? refused.PassUp<TNative>()
            : translate();

    [ReturnsResultCodes(21005, 61148)]
    private static Result Refusal<TOwner>(object translator, IGenericCommand command, IStorageContainer container, ILogger<TOwner> logger) =>
        OperationRefusal(translator, container, logger) is { IsSuccess: false } notStated
            ? notStated
            : StoredFilterOffsets.Refusal(command, container, logger);

    [ReturnsResultCodes(61148)]
    private static Result OperationRefusal<TOwner>(object translator, IStorageContainer container, ILogger<TOwner> logger)
    {
        if (translator is not IStatesOperations { Operations.Count: > 0 } states)
            return Result.Succeeded();

        return DataOperationRule.Check(container, states.Operations, logger);
    }
}
