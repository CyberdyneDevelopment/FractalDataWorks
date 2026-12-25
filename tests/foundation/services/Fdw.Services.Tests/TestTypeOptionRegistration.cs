using System.Runtime.CompilerServices;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Tests.Configuration;
using Fdw.Services.Tests.Steps;
using Fdw.Services.Tests.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Tests;

/// <summary>
/// Registers this assembly's own type options: the registration generator registers options found in referenced assemblies, never a project's own
/// (FDW-3541). It is the one place they are registered (FDW-8208).
/// </summary>
/// <remarks>
/// Why a module initializer: a type collection freezes the first time it is read, and after that a registration throws. The assembly holds xUnit classes that
/// share <see cref="ServicesTypeCollectionFixture"/> and Reqnroll scenarios that do not, and either can run first. The runtime runs a module initializer before
/// any other code of the assembly, so every member is registered before any test or scenario reads a collection. <c>RegisterMember</c> is idempotent.
/// </remarks>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Register()
    {
        ConfigurationValidators.RegisterMember(new TestRootConfigurationNoValidation());
        ConfigurationValidators.RegisterMember(new TestUnmappedRootConfigurationNoValidation());
        ConfigurationValidators.RegisterMember(new TestOpConfigurationNoValidation());
        ConfigurationValidators.RegisterMember(new TestMapConfigurationNoValidation());
        ConfigurationValidators.RegisterMember(new TestDualConfigNoValidation());
        ConfigurationValidators.RegisterMember(new TestSluggedConfigNoValidation());

        ConfigurationCommands.RegisterMember(new DefaultConfigurationProviderTests.TestConfigurationCommand());
        ConfigurationCommands.RegisterMember(new DefaultConfigurationProviderGetByIdTests.TestChildCommand());
        ConfigurationCommands.RegisterMember(new RecursiveCascadeSaveTests.TestOpCommand());
        ConfigurationCommands.RegisterMember(new RecursiveCascadeSaveTests.TestMapCommand());
        ConfigurationCommands.RegisterMember(new TestUncopiedConfigCommand());
        ConfigurationCommands.RegisterMember(new TestSluggedConfigCommand());
        ConfigurationCommands.RegisterMember(new DefaultConfigurationProviderTests.TestKvpCommand());
        ConfigurationCommands.RegisterMember(new DefaultConfigurationProviderTests.TestContainerCommand());
        ConfigurationCommands.RegisterMember(new DefaultConfigurationProviderTests.TestContainerFieldCommand());

        // The connection domain's record, which the map summary scenarios page through the connection provider (FDW-8515).
        PocoMapperCollection.RegisterMember(new ConnectionDomainConfigurationPocoMapper());

        // DataStoreOwnership.feature (FDW-8980): a workspace resource kind that states it cannot be owned.
        WorkspaceItemTypes.RegisterMember(new TestUnownedWorkspaceItemType());
        WorkspaceItemTypes.RegisterMember(new TestMembersOnlyWorkspaceItemType());

        PocoMapperCollection.RegisterMember(new TestDualConfigPocoMapper());
        PocoMapperCollection.RegisterMember(new TestUncopiedConfigMapper());

        // The members whose record carries a slug (FDW-9992): the domain refuses an implementation whose type has no mapper, so both are mapped.
        PocoMapperCollection.RegisterMember(new SluggedDomainRecordPocoMapper());
        PocoMapperCollection.RegisterMember(new TestSluggedConfigPocoMapper());

        PocoMapperCollection.RegisterMember(new TestRootConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new TestOpConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new TestMapConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new TestKvpConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new TestContainerConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new TestContainerFieldConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new SettingRowPocoMapper());
        PocoMapperCollection.RegisterMember(new TreeNodeConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());

        // ChildCommandsAtStart.feature: the orphan list and its child are mapped, so the domain's check walks the list and refuses it for its missing
        // save command (SERVICES-60005). Unregistered, the check would refuse the type for having no mapper instead (FDW-8314).
        PocoMapperCollection.RegisterMember(new OrphanListConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new OrphanChildConfigurationPocoMapper());

        // InitOnlyAtStart.feature (FDW-8590): the types with an init-only property are mapped, so the mapper answers for them and the domain's check reaches the
        // init-only refusals (SERVICES-60011, SERVICES-60012). Unregistered, the check refuses them for having no mapper (SERVICES-60007) instead.
        PocoMapperCollection.RegisterMember(new InitOnlyDomainRecordPocoMapper());
        PocoMapperCollection.RegisterMember(new InitOnlyListDomainRecordPocoMapper());
        PocoMapperCollection.RegisterMember(new InitOnlyListConfigurationPocoMapper());
    }
}
