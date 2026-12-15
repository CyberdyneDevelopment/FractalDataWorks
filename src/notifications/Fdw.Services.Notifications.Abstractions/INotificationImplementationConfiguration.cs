using Fdw.Configuration;
using Fdw.Services.SecretManagers.Abstractions;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The configuration contract every notification channel binds to.
/// </summary>
/// <remarks>
/// Lives here rather than beside the class because a contract in this package cannot name a type in
/// the core package — the dependency runs the other way. Declaring the interface here is what lets
/// <see cref="INotificationServiceProvider"/> name its configuration at all.
/// <para>
/// The contract needs no description. A notification whose kind keeps one implements <see cref="IDescribedConfiguration"/> as well; its text is kept in the descriptions table
/// under the type Notification. A notification that does not implement it is saved and read with no description, and nothing is written for it.
/// </para>
/// </remarks>
public interface INotificationImplementationConfiguration : IImplementationConfiguration, ISecretReference
{
    /// <summary>Gets or sets whether the notification is enabled. Stored on the domain row; every implementation declares it.</summary>
    bool IsEnabled { get; set; }

    // The secret manager name, the secret key name and the administrator who stated them are the members of ISecretReference (FDW-9223):
    // only a platform administrator states which secret a notification reads, and a notification whose reference no administrator stated
    // does not read it.
}
