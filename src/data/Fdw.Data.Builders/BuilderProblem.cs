using System;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Builders;

/// <summary>
/// An input a builder call was given that it cannot use, kept until <c>Build</c> answers with it. A fluent call returns the builder, so it cannot answer a
/// result itself; the first problem a builder recorded is what its <c>Build</c> returns, before any of its other checks (FDW-7937, FDW-7938). A problem is
/// a refusal with a code, or a failure or a cancel a call received, which <c>Build</c> answers whole and never refuses as something absent (FDW-6067).
/// </summary>
internal sealed class BuilderProblem
{
    // Why the answer waits for a logger: the build writes its refusal under its own code when it answers with it (FDW-9079), and a fluent call that
    // records the problem has no answer to give yet.
    private readonly Func<ILogger, Result> _answer;

    /// <summary>Initializes a new instance of the <see cref="BuilderProblem"/> class: a refusal.</summary>
    /// <param name="code">The result code the build refuses with.</param>
    /// <param name="details">The details of the refusal.</param>
    public BuilderProblem(IResultCode code, IResultDetails? details)
    {
        _answer = logger => Failure.From(code, logger, details);
    }

    private BuilderProblem(Result received)
    {
        _answer = _ => received;
    }

    /// <summary>What the build answers: the refusal, logged to the build's logger, or the failure or cancel a call received, whole.</summary>
    /// <param name="logger">The build's logger.</param>
    /// <returns>The refusal, or the failure or cancel received.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result Answer(ILogger logger) => _answer(logger);

    /// <summary>A failure or a cancel a call received (FDW-6067): the build answers it as it is.</summary>
    /// <param name="received">The failed or cancelled result the call received.</param>
    /// <returns>The problem.</returns>
    public static BuilderProblem Passed(Result received) => new(received);

    /// <summary>A problem a call raised, with the name of the call in the details.</summary>
    /// <param name="code">The result code the build refuses with.</param>
    /// <param name="call">The builder call that was given the absent input.</param>
    /// <returns>The problem.</returns>
    public static BuilderProblem InCall(IResultCode code, string call) => new(code, ResultDetails.Create("Call", call));
}
