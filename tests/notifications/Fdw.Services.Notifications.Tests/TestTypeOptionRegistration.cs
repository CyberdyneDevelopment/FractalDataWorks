using System.Runtime.CompilerServices;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.System;
using Fdw.Services.Notifications.Tests.Services;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// Registers this assembly's own type options: the registration generator registers options found in referenced assemblies, never a project's own
/// (FDW-3541), so a mapper written here is in no collection until it is registered (FDW-8590).
/// </summary>
/// <remarks>
/// Why a module initializer: a type collection freezes the first time it is read, and after that a registration throws. The runtime runs a module initializer
/// before any other code of the assembly, so the mapper is registered before any test reads the collection. <c>RegisterMember</c> is idempotent.
/// </remarks>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Register()
    {
        PocoMapperCollection.RegisterMember(new InitOnlyNotificationConfigurationMapper());
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new NotificationDomainConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new SystemNotificationConfigurationPocoMapper());
    }
}
