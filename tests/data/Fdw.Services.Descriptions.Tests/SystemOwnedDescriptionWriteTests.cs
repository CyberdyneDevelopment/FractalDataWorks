using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Descriptions.Configuration;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Descriptions.Tests;

/// <summary>
/// A platform administrator's write of a description of a thing the system tenant owns (FDW-8411): with the setting on, for a secret manager or an organization
/// role whose own row belongs to the system tenant, the write runs after the thing's own unit commits, in a unit of its own with a system session stamped for the
/// system tenant. Whose a thing is, is read from its own row. Everything else is written in the thing's unit, as the caller, as before.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class SystemOwnedDescriptionWriteTests
{
    private const string Setting = SettingDefinitions.SystemOwnedDescriptionAdministration;
    private static readonly Guid Manager = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid SystemTenant = AuthConstants.SystemTenantId;
    private static readonly Guid OtherTenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid DefaultTenant = Guid.Parse("EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE");

    private readonly Accessor _accessor = new();
    private readonly Mock<IDescriptionConfigurationProvider> _descriptions = new(MockBehavior.Strict);
    private readonly List<(string Text, IAuthenticationContext? Session, bool InOwnerUnit)> _saved = [];
    private readonly List<(Guid Id, IAuthenticationContext? Session)> _deleted = [];
    private readonly Mock<IDataGatewayTransaction> _ownerTransaction = new();
    private ConfigurationWriteScope? _ownerUnit;
    private Guid? _owningTenant = SystemTenant;
    private Guid? _systemReadTenant;
    private readonly List<IAuthenticationContext?> _systemReads = [];
    private IGenericResult _elevatedSave = GenericResult.Success();

    [Fact]
    [Trait("Priority", "P0")]
    public async Task WithTheSettingOffTheDescriptionIsWrittenInTheThingsUnitAsTheCallerAsBefore()
    {
        var service = await Service(stated: null, Administrator());

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _saved.ShouldHaveSingleItem().InOwnerUnit.ShouldBeTrue();
        _descriptions.Verify(d => d.InUnit(It.IsAny<Func<ConfigurationWriteScope, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("roleOnly")]
    [InlineData("claimOnly")]
    [InlineData("otherType")]
    public async Task WithTheSettingOnAnyOtherCallerOrTypeIsWrittenInTheThingsUnit(string which)
    {
        var caller = which switch
        {
            "roleOnly" => Caller(admin: true, globalTenant: false),
            "claimOnly" => Caller(admin: false, globalTenant: true),
            _ => Administrator(),
        };
        var service = await Service(stated: "true", caller);

        var written = await Describe(service, which == "otherType" ? "DataSet" : SecretManagerDescriptionType.OptionName);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _saved.ShouldHaveSingleItem().InOwnerUnit.ShouldBeTrue();
    }

    // A Restricted description of a thing of another tenant is hidden from a global-tenant administrator too; whose the thing is comes from its own row, so it
    // stays that tenant's and is written as the caller, in its unit (FDW-8411 review).
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingOfAnotherTenantIsWrittenAsTheCallerInItsUnitAndNeverStampedForTheSystemTenant()
    {
        _owningTenant = OtherTenant;
        var administrator = Administrator();
        var service = await Service(stated: "true", administrator);

        var written = await Describe(service, OrganizationRoleDescriptionType.OptionName);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        var save = _saved.ShouldHaveSingleItem();
        save.InOwnerUnit.ShouldBeTrue();
        save.Session.ShouldBeSameAs(administrator);
    }

    // A role the seed made with no tenant took the column's default tenant: it is not the system tenant's, so it is never reached (Release-Supervisor's ruling).
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARoleSeededWithNoTenantIsNotCoveredAndIsWrittenInItsUnit()
    {
        _owningTenant = DefaultTenant;
        var service = await Service(stated: "true", Administrator());

        var written = await Describe(service, OrganizationRoleDescriptionType.OptionName);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _saved.ShouldHaveSingleItem().InOwnerUnit.ShouldBeTrue();
    }

    // Also the first description of a seeded thing: it has no description rows yet, and is stamped for the system tenant, never the global one.
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(SecretManagerDescriptionType.OptionName)]
    [InlineData(OrganizationRoleDescriptionType.OptionName)]
    public async Task ASystemTenantThingsDescriptionIsWrittenAfterTheThingCommitsWithASystemSessionForTheSystemTenant(string type)
    {
        var administrator = Administrator();
        var service = await Service(stated: "true", administrator);

        var written = await Describe(service, type);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _saved.ShouldBeEmpty();

        var committed = await _ownerUnit!.Commit(TestContext.Current.CancellationToken);

        committed.IsSuccess.ShouldBeTrue(committed.CurrentMessage);
        var save = _saved.ShouldHaveSingleItem();
        save.InOwnerUnit.ShouldBeFalse();
        save.Session.ShouldBeOfType<SystemAuthenticationContext>().ActiveTenantId.ShouldBe(SystemTenant);
        _accessor.Current.ShouldBeSameAs(administrator);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAdministratorsRemovalOfASystemTenantThingRemovesItsDescriptionAfterTheThingCommits()
    {
        var service = await Service(stated: "true", Administrator(), heldRows: 1);

        var removed = await service.DeleteAbout(SecretManagerDescriptionType.OptionName, Manager, _ownerUnit!, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        _deleted.ShouldBeEmpty();
        (await _ownerUnit!.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        _deleted.ShouldHaveSingleItem().Session.ShouldBeOfType<SystemAuthenticationContext>().ActiveTenantId.ShouldBe(SystemTenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task WhenTheDescriptionWriteFailsTheAnswerIsItsOwnCodeTheThingStaysSavedAndTheSameChangeAgainWritesIt()
    {
        _elevatedSave = GenericResult.Failure(new Fdw.Messages.GenericMessage("the store refused the write"));
        var service = await Service(stated: "true", Administrator());
        await Describe(service, SecretManagerDescriptionType.OptionName);

        var committed = await _ownerUnit!.Commit(TestContext.Current.CancellationToken);

        committed.IsFailure.ShouldBeTrue();
        committed.Code!.Name.ShouldBe("DescriptionNotWrittenAfterOwner");
        _ownerTransaction.Verify(t => t.Commit(It.IsAny<CancellationToken>()), Times.Once);

        _elevatedSave = GenericResult.Success();
        _saved.Clear();
        _ownerUnit = await OwnerUnit();
        await Describe(service, SecretManagerDescriptionType.OptionName);
        (await _ownerUnit.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        _saved.ShouldHaveSingleItem().InOwnerUnit.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStatedValueThatIsNotTrueOrFalseRefusesTheWriteAndIsNeverReadAsFalse()
    {
        var service = await Service(stated: "sometimes", Administrator());

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.Code!.Name.ShouldBe("SystemOwnedAdministrationInvalid");
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task WithTheSettingOnAHostWithNoAdministratorRoleRefusesTheWrite()
    {
        var service = await Service(stated: "true", Administrator(), roles: false);

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.Code!.Name.ShouldBe("SystemRolesNotRegistered");
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingWhoseRowTheUnitCannotFindIsRefusedAndNeverTakenAsNotTheSystems()
    {
        _owningTenant = null;
        var service = await Service(stated: "true", Administrator());

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.Code!.Name.ShouldBe("OwningRowNotFound");
        _saved.ShouldBeEmpty();
        _systemReads.ShouldHaveSingleItem().ShouldBeOfType<SystemAuthenticationContext>().ActiveTenantId.ShouldBe(SystemTenant);
    }

    // FDW-9431: a row policy hides a system-tenant row from the caller's session, so the unit's read finds nothing; the read in the system scope finds it.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(SecretManagerDescriptionType.OptionName)]
    [InlineData(OrganizationRoleDescriptionType.OptionName)]
    public async Task ASystemTenantRowTheCallersPolicyHidesIsFoundInTheSystemScopeAndWrittenAfterTheThingCommits(string type)
    {
        _owningTenant = null;
        _systemReadTenant = SystemTenant;
        var administrator = Administrator();
        var service = await Service(stated: "true", administrator);

        var written = await Describe(service, type);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _systemReads.ShouldHaveSingleItem().ShouldBeOfType<SystemAuthenticationContext>().ActiveTenantId.ShouldBe(SystemTenant);
        _saved.ShouldBeEmpty();

        var committed = await _ownerUnit!.Commit(TestContext.Current.CancellationToken);

        committed.IsSuccess.ShouldBeTrue(committed.CurrentMessage);
        var save = _saved.ShouldHaveSingleItem();
        save.InOwnerUnit.ShouldBeFalse();
        save.Session.ShouldBeOfType<SystemAuthenticationContext>().ActiveTenantId.ShouldBe(SystemTenant);
        _accessor.Current.ShouldBeSameAs(administrator);
    }

    // A row the caller cannot see that the system scope finds in another tenant is not the system's, and nothing of it is answered: the write is refused as not found.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARowTheSystemScopeFindsInAnotherTenantIsRefusedAsNotFound()
    {
        _owningTenant = null;
        _systemReadTenant = OtherTenant;
        var service = await Service(stated: "true", Administrator());

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.Code!.Name.ShouldBe("OwningRowNotFound");
        _saved.ShouldBeEmpty();
    }

    // A row the caller's unit sees is never read again in the system scope.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARowTheCallersUnitSeesIsNeverReadInTheSystemScope()
    {
        _owningTenant = OtherTenant;
        _systemReadTenant = SystemTenant;
        var service = await Service(stated: "true", Administrator());

        var written = await Describe(service, SecretManagerDescriptionType.OptionName);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _systemReads.ShouldBeEmpty();
        _saved.ShouldHaveSingleItem().InOwnerUnit.ShouldBeTrue();
    }

    private Task<IGenericResult> Describe(DescriptionService service, string type)
        => service.Describe(type, "Text", Manager, "MsSqlSecrets", "Fronts the SQL secrets", _ownerUnit!, TestContext.Current.CancellationToken);

    private async Task<DescriptionService> Service(string? stated, IAuthenticationContext caller, bool roles = true, int heldRows = 0)
    {
        _accessor.Current = caller;
        _ownerUnit = await OwnerUnit();
        _descriptions
            .Setup(d => d.InUnit(It.IsAny<Func<ConfigurationWriteScope, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<ConfigurationWriteScope, Task<IGenericResult>>, CancellationToken>((work, _) => work(null!));
        _descriptions
            .Setup(d => d.ReadCurrent(It.IsAny<FilterExpression>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<DescriptionDomainConfiguration>>.Success(Held(heldRows)));
        _descriptions
            .Setup(d => d.Save<IDescriptionImplementationConfiguration>(
                It.IsAny<IDescriptionImplementationConfiguration>(), "Description", "Description", It.IsAny<string>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDescriptionImplementationConfiguration part, string _, string _, string _, ConfigurationWriteScope unit, CancellationToken _) =>
            {
                var inOwner = ReferenceEquals(unit, _ownerUnit);
                _saved.Add((part.Text, _accessor.Current, inOwner));
                return inOwner ? GenericResult.Success() : _elevatedSave;
            });
        _descriptions
            .Setup(d => d.Delete(It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, ConfigurationWriteScope, CancellationToken>((id, _, _) => _deleted.Add((id, _accessor.Current)))
            .ReturnsAsync(GenericResult.Success());
        var roleConfiguration = new Mock<ISystemRoleConfiguration>();
        roleConfiguration.SetupGet(r => r.AdminRoleName).Returns("Admin");
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(10);
        var configuration = new Mock<IConfigurationGateway>();
        configuration
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _systemReads.Add(_accessor.Current);
                return GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                    _systemReadTenant is { } tenant
                        ? [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = Manager, ["RowId"] = 1, ["TenantId"] = tenant }]
                        : []);
            });
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(configuration.Object));
        return new DescriptionService(
            _descriptions.Object, new Stated(stated), gateways.Object, _accessor, 4000, new DefaultDescriptionServiceType(),
            roles ? roleConfiguration.Object : null, NullLogger<DescriptionService>.Instance);
    }

    private static List<DescriptionDomainConfiguration> Held(int rows)
    {
        List<DescriptionDomainConfiguration> held = [];
        for (var ordinal = 1; ordinal <= rows; ordinal++)
        {
            held.Add(new DescriptionDomainConfiguration
            {
                Id = Guid.NewGuid(), Name = $"SecretManager/Text/d1/en-US/{ordinal}", DescriptionType = SecretManagerDescriptionType.OptionName,
                DescriptionSubType = "Text", ThingId = Manager, Language = "en-US", Ordinal = ordinal, ThingName = "MsSqlSecrets", Text = "Seeded",
            });
        }

        return held;
    }

    // The thing's own unit: it commits, and answers the read of the thing's row with the tenant the test states (no row when none is stated).
    private async Task<ConfigurationWriteScope> OwnerUnit()
    {
        _ownerTransaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _ownerTransaction
            .Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                _owningTenant is { } tenant
                    ? [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = Manager, ["RowId"] = 1, ["TenantId"] = tenant }]
                    : []));
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.BeginTransaction("Platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(_ownerTransaction.Object));
        var begun = await ConfigurationWriteScope.Begin(gateway.Object, "Platform", NullLogger.Instance, TestContext.Current.CancellationToken);
        return begun.Value!;
    }

    private static IAuthenticationContext Administrator() => Caller(admin: true, globalTenant: true);

    private static IAuthenticationContext Caller(bool admin, bool globalTenant)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        caller.SetupGet(c => c.UserId).Returns("11111111-0000-0000-0000-000000000001");
        caller.SetupGet(c => c.ActiveTenantId).Returns(Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"));
        caller.SetupGet(c => c.Roles).Returns(admin ? ["Admin"] : ["Reader"]);
        caller.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = globalTenant ? "true" : "false" });
        return caller.Object;
    }

    private sealed class Accessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    // A server that writes today's descriptions in en-US and states this value of the setting; null states none.
    private sealed class Stated(string? systemOwned) : IEffectiveSettingsProvider
    {
        public Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)
            => Task.FromResult(Read<T>(settingName, tenantId, roleName));

        public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
        {
            string? held = settingName switch
            {
                SettingDefinitions.DescriptionLanguage => "en-US",
                Setting => systemOwned,
                _ => null,
            };
            return GenericResult<StatedSetting<T>>.Success(held is null ? StatedSetting<T>.Nothing : StatedSetting<T>.Of((T)(object)held));
        }
    }
}
