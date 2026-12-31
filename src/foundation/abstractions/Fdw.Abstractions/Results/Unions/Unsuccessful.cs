using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Results;

/// <summary>
/// A failure or a cancel (FDW-8210): what a result holds when it did not succeed, and what a failure is chained over. It is never a success.
/// </summary>
/// <remarks>Reading a <c>default</c> one throws, because it holds no case.</remarks>
public union Unsuccessful(Failure, Cancelled)
{
    // A default union holds no case: FDW078 refuses one at compile time, and reading one throws here, as a switch over it would.
    internal IUnsuccessfulCase Case => Value as IUnsuccessfulCase ?? throw new InvalidOperationException("A default result holds no case.");

    /// <summary>Gets the code: a failure's own, or <see langword="null"/> when it has none; a cancel's 10010.</summary>
    public IResultCode? Code => Case.Code;

    /// <summary>Gets the number <c>ResultTypes.ByCode</c> takes: a failure's <see cref="Failure.Number"/>, a cancel's 10010.</summary>
    public int? Number => Case.Number;

    /// <summary>Gets the messages, in the order they were added.</summary>
    public IReadOnlyList<IGenericMessage> Messages => Case.Messages;

    /// <summary>Gets the details, or <see langword="null"/> when there are none.</summary>
    public IResultDetails? Details => Case.Details;

    /// <summary>Gets a value indicating whether this is a failure (FDW-8212).</summary>
    public bool IsFailure => this is Failure;

    /// <summary>Gets a value indicating whether this is a cancel (FDW-8212).</summary>
    public bool IsCancelled => this is Cancelled;

    /// <summary>Gets the codes of the failure or the cancel and of its causes, outermost first, as 1.x's CodeChain (FDW-8212).</summary>
    public IReadOnlyList<IResultCode> CodeChain => Case.CodeChain;

    /// <summary>Gets the failure or cancel below this one, or <see langword="null"/> when there is none.</summary>
    public Unsuccessful? Cause => Case.Cause;

    /// <summary>
    /// Puts a code in front of a failure. A cancel stays a cancel, with the code's text added.
    /// </summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>The outer failure, or the cancel; the failure <see cref="FailureGivenNonFailureNumber"/> when the code's number is below 20000.</returns>
    public Unsuccessful Chain(IResultCode code, IResultDetails? details = null) => Case.Chain(code, details);

    /// <summary>The same as the other <c>Chain</c>, and logs the code.</summary>
    /// <param name="code">The outer code, numbered 20000 or more.</param>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="details">Optional details.</param>
    /// <returns>What the other <c>Chain</c> returns. Nothing is logged when the code's number is below 20000.</returns>
    public Unsuccessful Chain(IResultCode code, ILogger logger, IResultDetails? details = null)
    {
        if (code.Id >= FailureNumbers.First)
            code.Log(logger, details);

        return Case.Chain(code, details);
    }

    /// <summary>Keeps the case whole and adds the caller's message after its own.</summary>
    /// <param name="context">The caller's message, which says where it surfaced.</param>
    /// <returns>The same case with the message last.</returns>
    public Unsuccessful Caused(IGenericMessage context) => Case.Caused(context);

    /// <summary>Keeps the case whole and adds details; a key it already holds takes the new value.</summary>
    /// <param name="details">The details to add.</param>
    /// <returns>The same case with the details added.</returns>
    public Unsuccessful WithDetails(IResultDetails details) => Case.WithDetails(details);

    /// <summary>Gives this as a result with no value.</summary>
    /// <returns>The result that holds the same case.</returns>
    public Result ToResult() => Case.ToResult();

    /// <summary>Gives this as a result of any type.</summary>
    /// <typeparam name="T">The type of value the result would carry had it succeeded.</typeparam>
    /// <returns>The result that holds the same case.</returns>
    public Result<T> ToResult<T>() => Case.As<T>();
}
