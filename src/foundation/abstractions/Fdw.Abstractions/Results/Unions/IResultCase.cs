using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// What every case of a result union has (FDW-8436). The unions read it from the case they hold, so no member of theirs switches over the cases, and
/// a case added to a union brings its own answers.
/// </summary>
internal interface IResultCase
{
    /// <summary>Gets the messages, in the order they were added.</summary>
    IReadOnlyList<IGenericMessage> Messages { get; }

    /// <summary>Gets the details, or <see langword="null"/> when there are none.</summary>
    IResultDetails? Details { get; }

    /// <summary>Gets the code: the case's own, or <see langword="null"/> when it has none; a cancel's 10010.</summary>
    IResultCode? Code { get; }

    /// <summary>
    /// Gets the codes of the case and of its causes, outermost first, as 1.x's CodeChain read the inner results (FDW-8212): a success or a None
    /// gives its own code, or none.
    /// </summary>
    IReadOnlyList<IResultCode> CodeChain { get; }

    /// <summary>
    /// Gets the details of the case and of its causes, outermost first, as a walk of 1.x's InnerResult read them (FDW-8212): a success or a None
    /// gives its own, or none.
    /// </summary>
    IReadOnlyList<IResultDetails> DetailsChain { get; }

    /// <summary>
    /// Gets the innermost cause of a failure or a cancel, as 1.x's RootCause (FDW-8212); <see langword="null"/> for a success or a None, which holds no
    /// cause.
    /// </summary>
    Unsuccessful? RootCause { get; }

    /// <summary>Passes this case up as a result of another value type (FDW-8212).</summary>
    /// <typeparam name="TOther">The type of the value of the result passed up.</typeparam>
    /// <returns>A None, a failure or a cancel as it is; for a success, the failure <see cref="SuccessPassedUp"/>.</returns>
    Result<TOther> PassUp<TOther>();

    /// <summary>Gives why this case holds no value, read by the reasons a result gives (<see cref="ResultReasons"/>, FDW-8212).</summary>
    /// <param name="valueType">The name of the value type of the union read, which a None states as the value that is missing.</param>
    /// <returns>A failure's or a cancel's own last message (a cancel with none gives its cancel message, 10010); for a None, the message
    /// <see cref="MissingValue"/>.</returns>
    /// <exception cref="System.InvalidOperationException">The case is a success, which has no reason to give.</exception>
    IGenericMessage Reason(string valueType);

    /// <summary>Gets the messages a failure reader reads (FailureMessages, FirstFailureMessage; FDW-8212): a failure's own, none for any other case.</summary>
    IReadOnlyList<IGenericMessage> FailureMessages { get; }

    /// <summary>
    /// Gets the number of a failure's first message numbered as a failure, through its causes, as 1.x's FailureResultCode() read it (FDW-8212);
    /// <see langword="null"/> for any other case, a cancel included.
    /// </summary>
    int? FailureResultCode { get; }

    /// <summary>Gets a cancel's code number, as 1.x's CancelledResultCode() read it (FDW-8212); <see langword="null"/> for any other case.</summary>
    int? CancelledResultCode { get; }

    /// <summary>
    /// Gets the number ResultTypes.ByCode dispatches on, as 1.x's ResultCode() read it (FDW-8212): a failure's <see cref="FailureResultCode"/>, a
    /// cancel's <see cref="CancelledResultCode"/>, <see langword="null"/> for a success or a None.
    /// </summary>
    int? ResultCode { get; }

    /// <summary>
    /// Gets the name of the status this case stands for: its own status for a success or a None, Failure for a failure, Cancelled for a cancel
    /// (FDW-8212), so a refusal can say what it was handed without a switch over the cases.
    /// </summary>
    string StatusName { get; }

    /// <summary>
    /// Gives the case with the caller's message after its own, for the unions' Caused (FDW-8212): a failure or a cancel kept whole; a None the
    /// failure <see cref="MissingValue"/>, which a None on a failure path is; a success throws ArgumentException, as 1.x's Caused did.
    /// </summary>
    /// <param name="context">The caller's message, which says where it surfaced.</param>
    /// <param name="valueType">The name of the value type of the union read, which a None states as missing.</param>
    /// <returns>The unsuccessful result with the message last.</returns>
    /// <exception cref="System.ArgumentException">The case is a success, which has nothing to carry.</exception>
    Unsuccessful CausedFor(IGenericMessage context, string valueType);

    /// <summary>
    /// Puts a code in front of the case, for the unions' Chain (FDW-8212): a failure or a cancel as its own Chain does; a None the failure
    /// <see cref="MissingValue"/> chained, its own messages kept; a success a failure of the code with the success's messages after the code's,
    /// as 1.x's Chain made one.
    /// </summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details.</param>
    /// <param name="valueType">The name of the value type of the union read, which a None states as missing.</param>
    /// <returns>The outer failure, or the cancel; the failure <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    Unsuccessful ChainedFor(IResultCode code, IResultDetails? details, string valueType);

    /// <summary>Gives the case with details added, as a result with no value, for <see cref="Result.WithDetails"/> (FDW-8212).</summary>
    /// <param name="details">The details to add; a key the case already holds takes the new value.</param>
    /// <returns>The same outcome with the details added.</returns>
    Result WithDetailsResult(IResultDetails details);
}
