using System;

namespace Fdw.Services.SecretManagers.Abstractions;

/// <summary>
/// A stored service that names a secret the platform holds, and records which platform administrator stated it (FDW-9223).
/// </summary>
/// <remarks>
/// Whoever can state which secret a service reads can make the service send any secret the platform holds, so the reference is a
/// platform administrator's alone (<see cref="SecretReferenceReservation"/>). The stored row does not say who wrote it, so the
/// administrator's id is kept here: a reference with no id was not stated by an administrator and is refused when the service
/// is used (<see cref="SecretReferenceReservation.RefuseAtUse(string, ISecretReference, Microsoft.Extensions.Logging.ILogger)"/>).
/// </remarks>
public interface ISecretReference
{
    /// <summary>Gets or sets the name of the secret manager that holds the secret, or <see langword="null"/> when the service reads none.</summary>
    string? SecretManagerName { get; set; }

    /// <summary>Gets or sets the key of the secret in the secret manager, or <see langword="null"/> when the service reads none.</summary>
    string? SecretKeyName { get; set; }

    /// <summary>Gets or sets the id of the platform administrator who stated the reference, or <see langword="null"/> when none did.</summary>
    Guid? SecretReferenceStatedBy { get; set; }
}
