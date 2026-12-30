using Xunit;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// Tests that record a host's override of a messaging limit with <see cref="Fdw.ServiceTypes.ServiceTypeDefaults.Override"/> change a process-wide store
/// that every other test reading a messaging default reads (<see cref="MessagingDefaults.Of"/>, a fixture's limits). A test that overrides
/// <c>MaxAnchors</c> to 0 would otherwise make a fixture in another class read a refusal, so these tests run alone (FDW-9522).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MessagingDefaultsOverrideCollection
{
    /// <summary>The collection's name, as the registration tests state it.</summary>
    public const string Name = "DefaultMessagingServiceType.UiFeedbackLimits";
}
