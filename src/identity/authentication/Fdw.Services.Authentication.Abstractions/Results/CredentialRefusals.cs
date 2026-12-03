using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// The failures a step returns when the credential it was given cannot be accepted (FDW-8575): the result code decides the status and the
/// text the caller reads, and the step's own message, which names the cause, stays in the chain for the operator.
/// </summary>
public static class CredentialRefusals
{
    /// <summary>A credential was presented and was not accepted.</summary>
    /// <param name="why">The step's message, naming the cause for the log: a wrong password and an unknown user are two messages and one answer.</param>
    /// <returns>A failure whose code is <c>CredentialRefused</c> (401).</returns>
    public static IGenericResult Refused(IGenericMessage why)
        => GenericResult.Chain(AuthenticationResultCodes.ByName("CredentialRefused"), GenericResult.Failure(why));

    /// <summary>No credential was presented for the step to check.</summary>
    /// <param name="why">The step's message, naming what was missing for the log.</param>
    /// <returns>A failure whose code is <c>CredentialNotPresented</c> (400).</returns>
    public static IGenericResult NotPresented(IGenericMessage why)
        => GenericResult.Chain(AuthenticationResultCodes.ByName("CredentialNotPresented"), GenericResult.Failure(why));
}
