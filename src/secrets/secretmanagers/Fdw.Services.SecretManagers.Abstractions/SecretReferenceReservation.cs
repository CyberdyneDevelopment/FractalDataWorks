using System;
using Fdw.Results;
using Fdw.Services.SecretManagers.Abstractions.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Abstractions;

/// <summary>
/// The one rule for who may state which secret a service reads: a platform administrator alone (FDW-9223, FDW-1327).
/// </summary>
/// <remarks>
/// <para>
/// A service that reads a secret by a manager name and a key name the caller stated would read any secret the platform holds, so
/// every route that takes such a reference from a caller asks this class, and the connection routes use the same comparison
/// (<see cref="IsChosen"/>). Naming it again unchanged, or clearing it, is not a choice and is allowed.
/// </para>
/// <para>
/// Why the administrator's id is kept (<see cref="ISecretReference.SecretReferenceStatedBy"/>): a stored row cannot say who wrote it,
/// so a reference stored before the reservation, or by any other path, is told apart from an administrator's by that id and is
/// refused when the service is used (<see cref="RefuseAtUse(string, ISecretReference, ILogger)"/>).
/// </para>
/// </remarks>
public static class SecretReferenceReservation
{
    /// <summary>The property name reported when the caller set the secret manager.</summary>
    public const string ManagerProperty = "SecretManagerName";

    /// <summary>The property name reported when the caller set the secret key.</summary>
    public const string KeyProperty = "SecretKeyName";

    /// <summary>Tells whether a stated value is a choice: it names something other than what was stored.</summary>
    /// <param name="was">The stored value, or <see langword="null"/> when there was none.</param>
    /// <param name="now">The value the request leaves.</param>
    /// <returns><see langword="true"/> when the request names a value that differs from the stored one; a cleared value is not a choice.</returns>
    public static bool IsChosen(string? was, string? now)
    {
        return !string.IsNullOrEmpty(now) && !string.Equals(now, was, StringComparison.Ordinal);
    }

    /// <summary>Finds the part of a reference a request set to a value of its own.</summary>
    /// <param name="before">The stored reference, or <see langword="null"/> for a service that does not exist yet.</param>
    /// <param name="after">The reference the request leaves.</param>
    /// <returns><see cref="KeyProperty"/> or <see cref="ManagerProperty"/> for the first part that is a choice, or <see langword="null"/> when neither is.</returns>
    public static string? Changed(SecretReference? before, SecretReference after)
    {
        if (IsChosen(before?.KeyName, after.KeyName))
            return KeyProperty;

        return IsChosen(before?.ManagerName, after.ManagerName) ? ManagerProperty : null;
    }

    /// <summary>Refuses a reference that a caller who is not a platform administrator set.</summary>
    /// <param name="owner">The service the reference belongs to, for the message.</param>
    /// <param name="before">The stored reference, or <see langword="null"/> for a service that does not exist yet.</param>
    /// <param name="after">The reference the request leaves.</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>Success, or <c>SecretReferenceReserved</c> naming the property the caller set.</returns>
    [ReturnsResultCodes(20002)]
    public static Result Refuse(string owner, SecretReference? before, SecretReference after, bool callerIsPlatformAdmin, ILogger logger)
    {
        if (callerIsPlatformAdmin)
            return Result.Succeeded();

        var chosen = Changed(before, after);
        return chosen is null
            ? Result.Succeeded()
            : Failure.From(
                SecretManagerResultCodes.ByName("SecretReferenceReserved"), logger, ResultDetails.Create("owner", owner, "property", chosen));
    }

    /// <summary>Works out the administrator the reference is recorded under after a request.</summary>
    /// <param name="owner">The service the reference belongs to, for the message.</param>
    /// <param name="before">The stored reference, or <see langword="null"/> for a service that does not exist yet.</param>
    /// <param name="beforeStatedBy">The administrator the stored reference is recorded under, or <see langword="null"/> when none.</param>
    /// <param name="after">The reference the request leaves.</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator.</param>
    /// <param name="callerId">The caller's user id, or <see langword="null"/> when the request carries none.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>
    /// The id to store: a None when the service reads no secret, or when the stored reference is unchanged and recorded under no one; the stored id when the reference is unchanged; the caller's id when a
    /// platform administrator stated or changed it. <c>SecretReferenceCallerUnknown</c> when an administrator states it with no id,
    /// and <c>SecretReferenceReserved</c> when a caller who is not an administrator changed it.
    /// </returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(20002, 20003)]
    public static Result<Guid?> Attest(
        string owner, SecretReference? before, Guid? beforeStatedBy, SecretReference after, bool callerIsPlatformAdmin, Guid? callerId, ILogger logger)
    {
        if (after.IsEmpty)
            return Result<Guid?>.NoValue();

        if (before is { } stored && stored.Equals(after))
            return beforeStatedBy is { } kept ? Result<Guid?>.Succeeded(kept) : Result<Guid?>.NoValue();

        var refused = Refuse(owner, before, after, callerIsPlatformAdmin, logger);
        if (!refused.IsSuccess)
            return refused.PassUp<Guid?>();

        return callerId is { } id && id != Guid.Empty
            ? Result<Guid?>.Succeeded(id)
            : Failure.From(
                SecretManagerResultCodes.ByName("SecretReferenceCallerUnknown"), logger, ResultDetails.Create("owner", owner));
    }

    /// <summary>Refuses to use a reference that no platform administrator stated.</summary>
    /// <param name="owner">The service the reference belongs to, for the message.</param>
    /// <param name="stored">The stored service.</param>
    /// <param name="logger">The service's logger.</param>
    /// <returns>Success when the service reads no secret or an administrator stated the reference; otherwise <c>SecretReferenceNotAttested</c>, and the secret is not read.</returns>
    [ReturnsResultCodes(100000)]
    public static Result RefuseAtUse(string owner, ISecretReference stored, ILogger logger)
    {
        return SecretReference.Of(stored).IsEmpty ? Result.Succeeded() : RefuseAtUse(owner, stored.SecretReferenceStatedBy, logger);
    }

    /// <summary>Refuses to use a reference that no platform administrator stated, for a service whose reference is kept as several fields (a connection's credentials, FDW-9302).</summary>
    /// <param name="owner">The service the reference belongs to, for the message.</param>
    /// <param name="statedBy">The platform administrator who stated the reference, or <see langword="null"/> when none is recorded; the caller has already found that the service names a reference to attest.</param>
    /// <param name="logger">The service's logger.</param>
    /// <returns>Success when an administrator stated the reference; otherwise <c>SecretReferenceNotAttested</c>, and the secret is not read.</returns>
    [ReturnsResultCodes(100000)]
    public static Result RefuseAtUse(string owner, Guid? statedBy, ILogger logger)
    {
        return statedBy is { } by && by != Guid.Empty
            ? Result.Succeeded()
            : Failure.From(
                SecretManagerResultCodes.ByName("SecretReferenceNotAttested"), logger, ResultDetails.Create("owner", owner));
    }
}
