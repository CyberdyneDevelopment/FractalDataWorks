using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// The failures a step returns when the credential it was given cannot be accepted (FDW-8575): the result code decides the status and the
/// text the caller reads, and the step's own message, which names the cause, stays in the chain for the operator.
/// </summary>
/// <remarks>
/// <para>
/// One refused sign-in writes one log line (FDW-9079, Release-Supervisor 2026-12-05: "ONE line per refused sign-in, no exception"). The
/// line is the one the step's own message wrote when the step built it with its MessageLogging method: it holds the cause and its
/// details, under the message's own code. <see cref="Refused"/> and <see cref="NotPresented"/> carry their result code on the chain
/// without a second write, so the code decides the status (401 or 400) and the client text and adds no line beside the cause.
/// </para>
/// <para>
/// Why no logger parameter: a refusal that took one wrote its own line beside the cause's, two lines for one refusal. The 1.8.0
/// signatures had none, and 1.8.1 keeps them.
/// </para>
/// </remarks>
public static class CredentialRefusals
{
    /// <summary>A credential was presented and was not accepted.</summary>
    /// <param name="why">The step's message, naming the cause for the log: a wrong password and an unknown user are two messages and one answer. It is the message the step's MessageLogging method returned, so it is already written once; this call writes nothing.</param>
    /// <returns>A failure whose code is <c>CredentialRefused</c> (401).</returns>
    [ReturnsResultCodes(50003)]
    [ReturnsCodesOfArgument(nameof(why))]
    public static Result Refused(IGenericMessage why)
        => Failure.From(why).Chain(AuthenticationResultCodes.ByName("CredentialRefused"));

    /// <summary>No credential was presented for the step to check.</summary>
    /// <param name="why">The step's message, naming what was missing for the log. It is the message the step's MessageLogging method returned, so it is already written once; this call writes nothing.</param>
    /// <returns>A failure whose code is <c>CredentialNotPresented</c> (400).</returns>
    [ReturnsResultCodes(20002)]
    [ReturnsCodesOfArgument(nameof(why))]
    public static Result NotPresented(IGenericMessage why)
        => Failure.From(why).Chain(AuthenticationResultCodes.ByName("CredentialNotPresented"));
}
