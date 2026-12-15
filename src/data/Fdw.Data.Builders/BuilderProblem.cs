using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.Builders;

/// <summary>
/// An input a builder call was given that it cannot use, kept until <c>Build</c> refuses with it. A fluent call returns the builder, so it cannot answer a
/// result itself; the first problem a builder recorded is the failure its <c>Build</c> returns, before any of its other checks (FDW-7937, FDW-7938).
/// </summary>
internal sealed class BuilderProblem
{
    /// <summary>Initializes a new instance of the <see cref="BuilderProblem"/> class.</summary>
    /// <param name="code">The result code the build refuses with.</param>
    /// <param name="details">The details of the refusal.</param>
    public BuilderProblem(IResultCode code, IResultDetails? details)
    {
        Code = code;
        Details = details;
    }

    /// <summary>Gets the result code the build refuses with.</summary>
    public IResultCode Code { get; }

    /// <summary>Gets the details of the refusal.</summary>
    public IResultDetails? Details { get; }

    /// <summary>A problem a call raised, with the name of the call in the details.</summary>
    /// <param name="code">The result code the build refuses with.</param>
    /// <param name="call">The builder call that was given the absent input.</param>
    /// <returns>The problem.</returns>
    public static BuilderProblem InCall(IResultCode code, string call) => new(code, ResultDetails.Create("Call", call));
}
