using System.Linq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Commands;
using Fdw.Services.Settings.Configuration;
using Fdw.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Data;

namespace Fdw.Services.Settings.Tests;

public sealed class DefaultEffectiveSettingsProviderTests
{
    private readonly Mock<IServerSettingConfigurationProvider> _server = new(MockBehavior.Loose);
    private readonly Mock<ITenantSettingConfigurationProvider> _tenant = new(MockBehavior.Loose);
    private readonly Mock<IRoleSettingConfigurationProvider> _role = new(MockBehavior.Loose);

    private readonly List<ServerSettingImplementationConfiguration> _serverSettings = [];
    private readonly List<TenantSettingImplementationConfiguration> _tenantSettings = [];
    private readonly List<RoleSettingImplementationConfiguration> _roleSettings = [];

    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    // Each domain provider is mocked on its own: the resolver reads a server setting by name and
    // the tenant and role overrides as lists, which is the whole surface it uses.
    public DefaultEffectiveSettingsProviderTests()
    {
        _server
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) =>
            {
                IServerSettingImplementationConfiguration? found = null;
                foreach (var setting in _serverSettings)
                {
                    if (string.Equals(setting.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        found = setting;
                        break;
                    }
                }

                return Task.FromResult<Result<IServerSettingImplementationConfiguration>>(
                    (found is null ? Result<IServerSettingImplementationConfiguration>.NoValue() : Result<IServerSettingImplementationConfiguration>.Succeeded(found)));
            });

        // No domain record of any name unless a test says there is one: a member read leaves out a record with no value row, so the provider asks the records.
        _server.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        _tenant.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        _role.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());

        _tenant.HoldsRows(() => Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded([.. _tenantSettings]));
        _role.HoldsRows(() => Result<IReadOnlyList<IRoleSettingImplementationConfiguration>>.Succeeded([.. _roleSettings]));
    }

    private DefaultEffectiveSettingsProvider CreateProvider() =>
        new(_server.Object, _tenant.Object, _role.Object, NullLogger<DefaultEffectiveSettingsProvider>.Instance);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsServerValueWhenNoTenantOrRole()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows");

        // Assert
        result.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsTenantOverrideWhenWithinCeiling()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", MaxValue = "5000", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "2000", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA);

        // Assert
        result.ShouldBe(2000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadClampsTenantOverrideToMaxValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", MaxValue = "5000", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "9999", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA);

        // Assert
        result.ShouldBe(5000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadClampsTenantOverrideToMinValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "Timeout", SettingValue = "30", DataType = "Int32", MinValue = "10", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "Timeout", SettingValue = "3", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "Timeout", TenantA);

        // Assert
        result.ShouldBe(10);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsRoleOverrideWithinTenantValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", MaxValue = "5000", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "3000", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Analyst", SettingName = "MaxRows", SettingValue = "2500", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA, "Analyst");

        // Assert
        result.ShouldBe(2500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadClampsRoleOverrideToMaxValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", MaxValue = "5000", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "3000", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Admin", SettingName = "MaxRows", SettingValue = "8000", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA, "Admin");

        // Assert
        result.ShouldBe(5000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsDefaultWhenSettingNotFound()
    {
        // Arrange
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "NonExistent");

        // Assert
        result.ShouldBe(default);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsDefaultForNullableWhenSettingNotFound()
    {
        // Arrange
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<string>(provider, "NonExistent");

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadConvertsDecimalType()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "Rate", SettingValue = "99.95", DataType = "Decimal", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<decimal>(provider, "Rate");

        // Assert
        result.ShouldBe(99.95m);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadConvertsBooleanType()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "EnableFeature", SettingValue = "true", DataType = "Boolean", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<bool>(provider, "EnableFeature");

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadReturnsStringDirectly()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "Greeting", SettingValue = "Hello World", DataType = "String", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<string>(provider, "Greeting");

        // Assert
        result.ShouldBe("Hello World");
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsForAValueThatDoesNotConvert()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "BadInt", SettingValue = "not-a-number", DataType = "Int32", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await provider.Read<int>("BadInt", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.FailureReason().Code.ShouldNotBeNull().ShouldContain("-9100");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadSkipsInactiveServerSetting()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsActive = false });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows");

        // Assert
        result.ShouldBe(default);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadSkipsInactiveTenantSetting()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "9999", IsActive = false });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA);

        // Assert
        result.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadIsCaseInsensitiveOnSettingName()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "maxrows");

        // Assert
        result.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Configuration")]
    public async Task ReadDoesNotClampNonNumericDataType()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "Label", SettingValue = "Default", DataType = "String", MaxValue = "100", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "Label", SettingValue = "TenantLabel", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<string>(provider, "Label", TenantA);

        // Assert
        result.ShouldBe("TenantLabel");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadSkipsInactiveRoleSetting()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "500", DataType = "Int32", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "2000", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Analyst", SettingName = "MaxRows", SettingValue = "9999", IsActive = false });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<int>(provider, "MaxRows", TenantA, "Analyst");

        // Assert
        result.ShouldBe(2000);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Configuration")]
    public async Task ReadClampsDecimalType()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "Rate", SettingValue = "50.0", DataType = "Decimal", MinValue = "10.0", MaxValue = "100.0", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "Rate", SettingValue = "200.5", IsActive = true });
        var provider = CreateProvider();

        // Act
        var result = await ValueOf<decimal>(provider, "Rate", TenantA);

        // Assert
        result.ShouldBe(100.0m);
    }

    // Why a stored 0 and an absent row are told apart: a read that stated nothing could not tell a stored 0 from an absent row, and a setting where 0 means
    // "no limit" must not turn an absent row into no limit (FDW-1209).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatedReadsAStoredZeroAsFound()
    {
        // Arrange
        _serverSettings.Add(new() { Name = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "0", DataType = "Int32", IsActive = true });
        var provider = CreateProvider();

        // Act
        var (found, value) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize);

        // Assert
        found.ShouldBeTrue();
        value.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatedReportsAnAbsentSettingAsNotFound()
    {
        // Arrange
        var provider = CreateProvider();

        // Act
        var (found, value) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize);

        // Assert
        found.ShouldBeFalse();
        value.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatedReportsAnInactiveSettingAsNotFound()
    {
        // Arrange
        _serverSettings.Add(new() { Name = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "0", DataType = "Int32", IsActive = false });
        var provider = CreateProvider();

        // Act
        var (found, _) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize);

        // Assert
        found.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatedFailsForAValueThatIsNotANumber()
    {
        // Arrange
        _serverSettings.Add(new() { Name = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "lots", DataType = "Int32", IsActive = true });
        var provider = CreateProvider();

        // Act
        var read = await provider.Read<int>(SettingDefinitions.ApiKeyMaxPaginationSize, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatedResolvesTheTenantAndRoleOverrides()
    {
        // Arrange
        _serverSettings.Add(new() { Name = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "0", DataType = "Int32", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "500", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Auditor", SettingName = SettingDefinitions.ApiKeyMaxPaginationSize, SettingValue = "20", IsActive = true });
        var provider = CreateProvider();

        // Act
        var (_, server) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize);
        var (_, tenant) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize, TenantA);
        var (_, role) = await Found<int>(provider, SettingDefinitions.ApiKeyMaxPaginationSize, TenantA, "Auditor");

        // Assert
        server.ShouldBe(0);
        tenant.ShouldBe(500);
        role.ShouldBe(20);
    }

    // The value a read of a setting that succeeded states, or the type's default where nothing states one: for the tests that judge what is resolved.
    private static async Task<T> ValueOf<T>(DefaultEffectiveSettingsProvider provider, string name, Guid? tenantId = null, string? roleName = null)
    {
        var read = await provider.Read<T>(name, tenantId, roleName, TestContext.Current.CancellationToken);
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        return readValue!.TryGetValue(out var value) ? value : default!;
    }

    // Whether a read that succeeded states a value, and the value.
    private static async Task<(bool Found, T Value)> Found<T>(DefaultEffectiveSettingsProvider provider, string name, Guid? tenantId = null, string? roleName = null)
    {
        var read = await provider.Read<T>(name, tenantId, roleName, TestContext.Current.CancellationToken);
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        return (readValue!.TryGetValue(out var value), value);
    }

    private static readonly GenericMessage StoreAway = new("The store is away");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsWhenTheServerReadFailsAndAnswersNeitherADefaultNorNothing()
    {
        // Arrange
        _server.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(StoreAway));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsWhenTheTenantReadFailsAndNeverAppliesThePlatformValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _tenant.HoldsRows(Result<IReadOnlyList<ITenantSettingImplementationConfiguration>> () => Failure.From(StoreAway));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsWhenTheRoleReadFailsAndNeverAppliesTheTenantOrPlatformValue()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _role.HoldsRows(Result<IReadOnlyList<IRoleSettingImplementationConfiguration>> () => Failure.From(StoreAway));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, "Analyst", TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsForARecordOfTheServerSettingWithNoValueRow()
    {
        // Arrange
        _server.Setup(p => p.Get(ServerSettingStore.AskingFor("MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = "MaxRows" }));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
        read.FailureReason().Code.ShouldNotBeNull().ShouldEndWith("60389");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsForARecordOfTheTenantSettingWithNoValueRow()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _tenant.Setup(p => p.Get(ServerSettingStore.AskingFor($"{TenantA}/MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = $"{TenantA}/MaxRows" }));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
        read.FailureReason().Code.ShouldNotBeNull().ShouldEndWith("60389");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadFailsForARecordOfTheRoleSettingWithNoValueRow()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _role.Setup(p => p.Get(ServerSettingStore.AskingFor($"{TenantA}/Analyst/MaxRows"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServerSettingStore.Records(new DomainConfiguration { Name = $"{TenantA}/Analyst/MaxRows" }));

        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, "Analyst", TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
        read.FailureReason().Code.ShouldNotBeNull().ShouldEndWith("60389");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadAnswersNothingStatedWhenNoRecordOfTheSettingExists()
    {
        // Act
        var read = await CreateProvider().Read<int>("MaxRows", TenantA, "Analyst", TestContext.Current.CancellationToken);

        // Assert
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.IsStated.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadStatesEachOfTheServerTenantAndRoleLayers()
    {
        // Arrange
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", MaxValue = "5000", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "MaxRows", SettingValue = "9999", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Auditor", SettingName = "MaxRows", SettingValue = "20", IsActive = true });
        var provider = CreateProvider();

        // Act
        var server = await provider.Read<int>("MaxRows", null, null, TestContext.Current.CancellationToken);
        var tenant = await provider.Read<int>("MaxRows", TenantA, null, TestContext.Current.CancellationToken);
        var role = await provider.Read<int>("MaxRows", TenantA, "Auditor", TestContext.Current.CancellationToken);

        // Assert
        server.HasSucceeded(out var serverRead).ShouldBeTrue(server.CurrentMessage);
        serverRead!.TryGetValue(out var serverValue).ShouldBeTrue();
        serverValue.ShouldBe(1000);
        tenant.HasSucceeded(out var tenantRead).ShouldBeTrue(tenant.CurrentMessage);
        tenantRead!.TryGetValue(out var tenantValue).ShouldBeTrue();
        tenantValue.ShouldBe(5000);
        role.HasSucceeded(out var roleRead).ShouldBeTrue(role.CurrentMessage);
        roleRead!.TryGetValue(out var roleValue).ShouldBeTrue();
        roleValue.ShouldBe(20);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadAnswersNothingStatedAndTheStoresFailure()
    {
        // Arrange
        var provider = CreateProvider();

        // Act
        var none = await provider.Read<int>("MaxRows", TenantA, "Analyst", TestContext.Current.CancellationToken);
        _server.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(StoreAway));
        var failed = await provider.Read<int>("MaxRows", TenantA, null, TestContext.Current.CancellationToken);

        // Assert
        none.HasSucceeded(out var noneSetting).ShouldBeTrue(none.CurrentMessage);
        noneSetting!.IsStated.ShouldBeFalse();
        failed.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AwaitedReadPassesTheCallersTokenToEachRead()
    {
        // Arrange: four settings between them reach every read: the server by name, the tenant and role rows by their fields and the member of each row found, and the
        // record check of each level that holds no row. NoServerRow stops at the server. NoTenantRow inherits the server value at the tenant level, which is not locked,
        // so its role level is read too, and it has no role row: the role rows are read by three calls and the role record is checked by two (NoTenantRow, NoRoleRow).
        using var source = new CancellationTokenSource();
        var token = source.Token;
        _serverSettings.Add(new() { Name = "AllLevels", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "AllLevels", SettingValue = "2000", IsActive = true });
        _roleSettings.Add(new() { TenantId = TenantA, RoleName = "Auditor", SettingName = "AllLevels", SettingValue = "20", IsActive = true });
        _serverSettings.Add(new() { Name = "NoTenantRow", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _serverSettings.Add(new() { Name = "NoRoleRow", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _tenantSettings.Add(new() { TenantId = TenantA, SettingName = "NoRoleRow", SettingValue = "2000", IsActive = true });
        var provider = CreateProvider();

        // Act
        var all = await provider.Read<int>("AllLevels", TenantA, "Auditor", token);
        var noServer = await provider.Read<int>("NoServerRow", TenantA, "Auditor", token);
        var noTenant = await provider.Read<int>("NoTenantRow", TenantA, "Auditor", token);
        var noRole = await provider.Read<int>("NoRoleRow", TenantA, "Auditor", token);

        // Assert
        all.IsSuccess.ShouldBeTrue(all.CurrentMessage);
        noServer.IsSuccess.ShouldBeTrue(noServer.CurrentMessage);
        noTenant.IsSuccess.ShouldBeTrue(noTenant.CurrentMessage);
        noRole.IsSuccess.ShouldBeTrue(noRole.CurrentMessage);
        _server.Verify(p => p.Get(It.IsAny<string>(), token), Times.Exactly(4));
        _server.Verify(p => p.Get(It.IsAny<string>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
        _tenant.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
        _role.Verify(p => p.Get(It.IsAny<CancellationToken>()), Times.Never);
        _server.Verify(p => p.Get(It.IsAny<DomainQuery>(), token), Times.Once);
        _tenant.Verify(p => p.Get(It.IsAny<DomainQuery>(), token), Times.Exactly(4));
        _role.Verify(p => p.Get(It.IsAny<DomainQuery>(), token), Times.Exactly(5));
        _tenant.Verify(p => p.Get(It.IsAny<Guid>(), token), Times.Exactly(2));
        _role.Verify(p => p.Get(It.IsAny<Guid>(), token), Times.Once);
        _tenant.Verify(p => p.Get(It.IsAny<Guid>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
        _role.Verify(p => p.Get(It.IsAny<Guid>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
        _server.Verify(p => p.Get(It.IsAny<DomainQuery>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
        _tenant.Verify(p => p.Get(It.IsAny<DomainQuery>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
        _role.Verify(p => p.Get(It.IsAny<DomainQuery>(), It.Is<CancellationToken>(seen => seen != token)), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadEndsWhenTheTokenIsCancelledBeforeTheFirstRead()
    {
        // Arrange: a domain read honors the token it is given.
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _server.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string _, CancellationToken seen) =>
            {
                seen.ThrowIfCancellationRequested();
                return Task.FromResult<Result<IServerSettingImplementationConfiguration>>(
                    Result<IServerSettingImplementationConfiguration>.Succeeded(_serverSettings[0]));
            });
        var provider = CreateProvider();

        // Act and Assert
        await Should.ThrowAsync<OperationCanceledException>(() => provider.Read<int>("MaxRows", null, null, source.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ReadEndsWhenTheTokenIsCancelledBetweenTheServerAndTheTenantRead()
    {
        // Arrange: the server read answers and the caller cancels; the tenant read honors the token it is given, and no value of a lower layer is answered.
        using var source = new CancellationTokenSource();
        _serverSettings.Add(new() { Name = "MaxRows", SettingValue = "1000", DataType = "Int32", IsActive = true });
        _server.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string _, CancellationToken _) =>
            {
                source.Cancel();
                return Task.FromResult<Result<IServerSettingImplementationConfiguration>>(
                    Result<IServerSettingImplementationConfiguration>.Succeeded(_serverSettings[0]));
            });
        _tenant.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .Returns((DomainQuery _, CancellationToken seen) =>
            {
                seen.ThrowIfCancellationRequested();
                return Task.FromResult(ServerSettingStore.Records());
            });
        var provider = CreateProvider();

        // Act and Assert
        await Should.ThrowAsync<OperationCanceledException>(() => provider.Read<int>("MaxRows", TenantA, null, source.Token));
    }
}

