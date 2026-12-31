using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Settings.Configuration;
using Fdw.Validation.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-8232: a server setting is in force for the whole server, so the server setting provider admits its write only from a caller acting in the global
/// tenant or a system context working for no tenant. Every writer goes through the provider: PATCH /platform/settings, POST and PATCH /settings/server.
/// </summary>
public sealed class ServerSettingWriteGateTests
{
    private static readonly Guid NamedTenant = Guid.CreateVersion7();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    public async System.Threading.Tasks.Task AWriteByACallerActingInANamedTenantIsRefusedWithItsCodeAndNothingIsRead()
    {
        // The gateway is strict and set up for nothing: a refusal that reached the store would fail the test on the call itself.
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant));

        var saved = await provider.Save(Row(), "ServerSetting", "ServerSetting", "MaxRows", TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        saved.Messages[^1].Code.ShouldBe("SETTINGS-102950");
        saved.CurrentMessage.ShouldNotBeNull().ShouldContain(NamedTenant.ToString());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    public void ARemovalByACallerActingInANamedTenantIsRefusedWithItsCode()
    {
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant));

        var removed = provider.AdmitsRemoval(Guid.CreateVersion7(), "MaxRows");

        removed.IsFailure.ShouldBeTrue();
        removed.Messages.ShouldContain(message => message.Code == "SETTINGS-102950");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    [InlineData(true, false, false, true)]   // a caller acting in the global tenant
    [InlineData(false, true, false, true)]   // a system context working for no tenant
    [InlineData(false, true, true, false)]   // a system context working for a named tenant: its row would belong to that tenant
    [InlineData(false, false, true, false)]  // a caller acting in a named tenant
    public void OnlyTheGlobalTenantOrASystemContextForNoTenantMayWriteAServerSetting(bool globalTenant, bool system, bool forATenant, bool admitted)
    {
        var provider = Provider(Caller(globalTenant, system, forATenant ? NamedTenant : null));

        provider.Admits(Row()).IsSuccess.ShouldBe(admitted);
        provider.AdmitsRemoval(Guid.CreateVersion7(), "MaxRows").IsSuccess.ShouldBe(admitted);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8232")]
    public void AProviderBuiltWithoutTheAccessorRefusesEveryWriteNeverLetsOneThrough()
    {
        var provider = new ServerSettingConfigurationProvider(
            NullLogger<ServerSettingConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "ServerSetting", new Lazy<IDescriptionWriter>(() => throw new InvalidOperationException("not used")),
            new Lazy<IDescriptionQueries>(() => throw new InvalidOperationException("not used")));

        var admitted = provider.Admits(Row());

        admitted.IsFailure.ShouldBeTrue();
        admitted.Messages[^1].Code.ShouldBe("SETTINGS-60388");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8429")]
    [InlineData(true, false, "Admin", true)]      // a platform administrator
    [InlineData(true, false, "admin", true)]      // the role's name in another case
    [InlineData(false, true, null, true)]         // a system context working for no tenant
    [InlineData(true, false, "Operator", false)]  // another caller acting in the global tenant
    [InlineData(true, false, null, false)]        // one that holds no role
    public void OnlyAPlatformAdministratorWritesASettingThatWidensWhatCallersReach(bool globalTenant, bool system, string? role, bool admitted)
    {
        var provider = Provider(Caller(globalTenant, system, null, role), AdminIs("Admin"));

        foreach (var setting in ReachSettings)
        {
            var judged = provider.Admits(Row(setting, "true"));

            judged.IsSuccess.ShouldBe(admitted, judged.CurrentMessage);
            if (!admitted)
                judged.Messages[^1].Code.ShouldBe("SETTINGS-102951");
        }
    }

    // FDW-9293: a removal is asked of the name the id's stored row has, so a setting only the platform administrator writes is removed only by the platform administrator.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9293")]
    [MemberData(nameof(PlatformOnlySettings))]
    public void AllowedAndReachSettingsAreRemovedOnlyByThePlatformAdministrator(string setting)
    {
        SettingDefinitions.TryGet(setting, out var definition).ShouldBeTrue();
        definition.PlatformAdministratorOnly.ShouldBeTrue();
        var id = Guid.CreateVersion7();

        var refused = Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Operator"), AdminIs("Admin")).AdmitsRemoval(id, setting);
        var admitted = Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Admin"), AdminIs("Admin")).AdmitsRemoval(id, setting);

        refused.IsFailure.ShouldBeTrue();
        refused.Messages[^1].Code.ShouldBe("SETTINGS-102951");
        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW9293")]
    public void AnotherServerSettingIsRemovedByAnyCallerActingInTheGlobalTenant()
        => Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Operator"), AdminIs("Admin")).AdmitsRemoval(Guid.CreateVersion7(), "MaxRows").IsSuccess.ShouldBeTrue();

    public static TheoryData<string> PlatformOnlySettings() =>
    [
        SettingDefinitions.AllowedOutboundAddresses,
        SettingDefinitions.AllowedRecipientDomains,
        SettingDefinitions.GlobalWorkloadReachesEveryTenant,
        SettingDefinitions.GlobalRunReachesSystemTenant,
        SettingDefinitions.ManualTriggerRecordsTenantOf,
        SettingDefinitions.GlobalCallerReachesSystemTenant,
        SettingDefinitions.RecheckAccessAfterIssue,
    ];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8429")]
    public void AnAdministratorOfANamedTenantIsRefusedAsEveryNamedTenantCallerIs()
    {
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant, role: "Admin"), AdminIs("Admin"));

        var judged = provider.Admits(Row(SettingDefinitions.GlobalCallerReachesSystemTenant, "true"));

        judged.IsFailure.ShouldBeTrue();
        judged.Messages[^1].Code.ShouldBe("SETTINGS-102950");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8429")]
    public void AHostWithoutSystemRolesRefusesTheWriteOfAPlatformAdministratorsSetting()
    {
        var provider = Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Admin"));

        var judged = provider.Admits(Row(SettingDefinitions.GlobalRunReachesSystemTenant, "true"));

        judged.IsFailure.ShouldBeTrue();
        judged.Messages[^1].Code.ShouldBe("SETTINGS-102951");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8429")]
    public void AnotherServerSettingIsStillWrittenByAnyCallerActingInTheGlobalTenantWithoutAskingForRoles()
    {
        var roles = new Lazy<ISystemRoleConfiguration?>(() => throw new InvalidOperationException("not asked"));

        Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Operator"), roles).Admits(Row()).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8429")]
    [InlineData("true", true)]
    [InlineData("False", true)]
    [InlineData("yes", false)]
    [InlineData("1", false)]
    public void ASettingThatWidensWhatCallersReachStatesTrueOrFalse(string value, bool valid)
        => new Validation.ServerSettingConfigurationValidator().Validate(Row(SettingDefinitions.GlobalWorkloadReachesEveryTenant, value)).IsValid.ShouldBe(valid);

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8428")]
    [InlineData("Caller")]
    [InlineData("Pipeline")]
    public void TheSettingThatChoosesTheTenantOfAManualTriggerStatesATextAndIsNotHeldToTrueOrFalse(string value)
        => new Validation.ServerSettingConfigurationValidator().Validate(Row(SettingDefinitions.ManualTriggerRecordsTenantOf, value, "String")).IsValid.ShouldBeTrue();

    // A value that is none of the run tenant choices would fail every manual trigger until it was fixed (FDW-8428): the write refuses it and lists the choices. The
    // match is exact, so a differently cased word is refused too, as the read would refuse it.
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8428")]
    [InlineData("Tenant")]
    [InlineData("caller")]
    [InlineData("PIPELINE")]
    [InlineData("Caller ")]
    [InlineData("true")]
    public void TheSettingThatChoosesTheTenantOfAManualTriggerRefusesAValueThatIsNoChoiceAndListsTheChoices(string value)
    {
        var result = new Validation.ServerSettingConfigurationValidator().Validate(Row(SettingDefinitions.ManualTriggerRecordsTenantOf, value, "String"));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldHaveSingleItem().ErrorMessage.ShouldBe("SettingValue of ManualTriggerRecordsTenantOf must be one of: Caller, Pipeline");
    }

    // The refusal is a result with a code, not a validator message alone (FDW-8491): the runner every configuration write goes through answers it as VALIDATION-20003,
    // whose number says category 2, Validation, so the mapper answers HTTP 400, and the client text carries the choices.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8428")]
    public void ARefusedValueOfTheManualTriggerSettingIsAnsweredWithTheValidationCodeAndTheChoices()
    {
        var result = ConfigurationValidatorRunner.Validate(Row(SettingDefinitions.ManualTriggerRecordsTenantOf, "Tenant", "String"), NullLogger<ServerSettingWriteGateTests>.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe("VALIDATION-20003");
        result.Messages[^1].Message.ShouldContain("must be one of: Caller, Pipeline");
    }

    // The list is the collection's own, so a choice added to it is allowed without a second list to keep.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8428")]
    public void TheChoicesTheSettingAllowsAreTheRunTenantChoicesTheCollectionHolds()
    {
        SettingDefinitions.TryGet(SettingDefinitions.ManualTriggerRecordsTenantOf, out var definition).ShouldBeTrue();

        definition.AllowedValues.ShouldBe([.. RunTenantChoices.All().Select(choice => choice.Name).Order(StringComparer.Ordinal)]);
    }

    // A setting held to no set of choices is not touched by the rule: the Boolean switches state true or false, a limit states what its type allows.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8428")]
    public void ASettingHeldToNoSetOfChoicesIsNotRefusedForItsValue()
    {
        SettingDefinitions.TryGet(SettingDefinitions.GlobalWorkloadReachesEveryTenant, out var definition).ShouldBeTrue();

        definition.AllowedValues.ShouldBeNull();
        new Validation.ServerSettingConfigurationValidator().Validate(Row("MaxRows", "anything", "String")).IsValid.ShouldBeTrue();
    }

    // FDW-10803: a required setting switched off or blank stops the host, so the write that leaves it so is refused with a code and HTTP 400.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW10803")]
    [InlineData("en-US", false)]
    [InlineData("", true)]
    [InlineData("  ", true)]
    public void AWriteThatLeavesARequiredSettingInactiveOrBlankIsRefusedWithItsCode(string value, bool active)
    {
        var judged = GlobalProvider().Admits(Row(SettingDefinitions.DescriptionLanguage, value, "String", active));

        judged.IsFailure.ShouldBeTrue();
        judged.Messages[^1].Code.ShouldBe("SETTINGS-22963");
        judged.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.DescriptionLanguage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW10803")]
    public void ARequiredSettingIsNotRemoved()
    {
        var judged = GlobalProvider().AdmitsRemoval(Guid.CreateVersion7(), SettingDefinitions.DescriptionLanguage);

        judged.IsFailure.ShouldBeTrue();
        judged.Messages[^1].Code.ShouldBe("SETTINGS-22963");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW10803")]
    public void ARequiredSettingInForceIsWrittenAndASettingThatIsNotRequiredMayBeSwitchedOff()
    {
        GlobalProvider().Admits(Row(SettingDefinitions.DescriptionLanguage, "de-DE", "String")).IsSuccess.ShouldBeTrue();
        GlobalProvider().Admits(Row(SettingDefinitions.DataOptionsDataStore, "OptionStore", "String", isActive: false)).IsSuccess.ShouldBeTrue();
        GlobalProvider().Admits(Row("MaxRows", "10", "Integer", isActive: false)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW10803")]
    public void ACallerOfANamedTenantIsRefusedAsTheCallerBeforeTheSettingIsJudged()
    {
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant));

        provider.Admits(Row(SettingDefinitions.DescriptionLanguage, "en-US", "String", isActive: false)).Messages[^1].Code.ShouldBe("SETTINGS-102950");
        provider.AdmitsRemoval(Guid.CreateVersion7(), SettingDefinitions.DescriptionLanguage).Messages[^1].Code.ShouldBe("SETTINGS-102950");
    }

    private static ServerSettingConfigurationProvider GlobalProvider() => Provider(Caller(globalTenant: true, system: false, tenant: null, role: "Admin"), AdminIs("Admin"));

    private static readonly string[] ReachSettings =
    [
        SettingDefinitions.GlobalWorkloadReachesEveryTenant,
        SettingDefinitions.GlobalRunReachesSystemTenant,
        SettingDefinitions.GlobalCallerReachesSystemTenant,
        SettingDefinitions.ManualTriggerRecordsTenantOf,
    ];

    private static Lazy<ISystemRoleConfiguration?> AdminIs(string role)
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.SetupGet(r => r.AdminRoleName).Returns(role);
        return new Lazy<ISystemRoleConfiguration?>(() => roles.Object);
    }

    private static ServerSettingConfigurationProvider Provider(IAuthenticationContext caller, Lazy<ISystemRoleConfiguration?>? systemRoles = null)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller);
        return new ServerSettingConfigurationProvider(
            NullLogger<ServerSettingConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "ServerSetting", new Lazy<IDescriptionWriter>(() => throw new InvalidOperationException("not used")),
            new Lazy<IDescriptionQueries>(() => throw new InvalidOperationException("not used")), accessor.Object, systemRoles);
    }

    private static IAuthenticationContext Caller(bool globalTenant, bool system, Guid? tenant, string? role = null)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal);
        if (globalTenant)
            claims["globalTenant"] = "true";

        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.Claims).Returns(claims);
        caller.SetupGet(c => c.IsSystemContext).Returns(system);
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        caller.SetupGet(c => c.Roles).Returns(role is null ? [] : [role]);
        return caller.Object;
    }

    private static ServerSettingImplementationConfiguration Row() => Row("MaxRows", "10", "Integer");

    private static ServerSettingImplementationConfiguration Row(string name, string value, string dataType = "Boolean", bool isActive = true) => new()
    {
        Name = name,
        DataType = dataType,
        SettingValue = value,
        IsActive = isActive,
    };
}
