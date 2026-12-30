namespace Fdw.Services.SecretManagers.Abstractions;

/// <summary>The secret a service reads, named by the secret manager that holds it and the key it has there (FDW-9223).</summary>
/// <param name="ManagerName">The name of the secret manager, or <see langword="null"/> when none is stated.</param>
/// <param name="KeyName">The key of the secret in that manager, or <see langword="null"/> when none is stated.</param>
public readonly record struct SecretReference(string? ManagerName, string? KeyName)
{
    /// <summary>Gets whether neither the manager nor the key is stated.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(ManagerName) && string.IsNullOrWhiteSpace(KeyName);

    /// <summary>Reads the reference a stored service states.</summary>
    /// <param name="stored">The stored service.</param>
    /// <returns>The manager and key it states.</returns>
    public static SecretReference Of(ISecretReference stored) => new(stored.SecretManagerName, stored.SecretKeyName);
}
