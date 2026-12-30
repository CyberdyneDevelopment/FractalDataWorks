using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Services.Connections.MsSql.Authentication;
using Fdw.Services.Connections.Results;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-1086: a connection's credentials are written through the connection and never read back. The caller sends the
/// values; the server chooses the secret manager (a server setting) and the secret names, points the connection at them,
/// and deletes the secrets the connection no longer names. A request that names a secret itself is refused.
/// </summary>
public class ConnectionCredentialStoreTests
{
    private const string Store = "MsSqlSecrets";
    private const string Field = "SecretKeyName";

    private const string MintedName = "Connection-0123456789abcdef0123456789abcdef-SecretKeyName";
    private const string ExternalManager = "CompanyVault";
    private const string ExternalName = "prod-warehouse-sql-password";

    private static readonly ConnectionCredentialField Password = new(Field, "Password", secret: true);

    private static (Mock<IConnectionType> Type, IConnectionImplementationConfiguration Connection) SqlAuthConnection(
        Dictionary<string, string?> values)
    {
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupGet(c => c.Name).Returns("Warehouse");
        var type = new Mock<IConnectionType>();
        type.SetupGet(t => t.Name).Returns("MsSql");
        type.Setup(t => t.CredentialSlots(connection.Object, It.IsAny<ILogger>()))
            .Returns(() => Result<ConnectionCredentialSlots>.Succeeded(ConnectionCredentialSlots.From("SqlAuth", [Password], values)));
        type.Setup(t => t.BindCredentials(connection.Object, It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<ILogger>()))
            .Returns((IConnectionImplementationConfiguration _, string manager, IReadOnlyDictionary<string, string> keys, ILogger _) =>
            {
                ConnectionCredentialSlots.Bind(values, manager, keys);
                return Result.Succeeded();
            });
        return (type, connection.Object);
    }

    private const string UsernameField = "UsernameSecretName";
    private const string PasswordField = "PasswordSecretName";

    private static (Mock<IConnectionType> Type, IConnectionImplementationConfiguration Connection) BasicConnection(
        Dictionary<string, string?> values)
    {
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupGet(c => c.Name).Returns("Warehouse");
        var fields = new List<ConnectionCredentialField>
        {
            new(UsernameField, "User name", secret: false),
            new(PasswordField, "Password", secret: true)
        };
        var type = new Mock<IConnectionType>();
        type.SetupGet(t => t.Name).Returns("Http");
        type.Setup(t => t.CredentialSlots(connection.Object, It.IsAny<ILogger>()))
            .Returns(() => Result<ConnectionCredentialSlots>.Succeeded(ConnectionCredentialSlots.From("Basic", fields, values)));
        type.Setup(t => t.BindCredentials(connection.Object, It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<ILogger>()))
            .Returns((IConnectionImplementationConfiguration _, string manager, IReadOnlyDictionary<string, string> keys, ILogger _) =>
            {
                ConnectionCredentialSlots.Bind(values, manager, keys);
                return Result.Succeeded();
            });
        return (type, connection.Object);
    }

    private static (IServiceProvider Services, Mock<ISecretManager> Manager) Services(string? credentialStore, bool setSucceeds = true, bool setCancels = false)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<string>(SettingDefinitions.ConnectionCredentialSecretManager, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<string>>.Succeeded(StatedSetting<string>.Of(credentialStore!)));

        var manager = new Mock<ISecretManager>();
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ISecretManagerCommand<SecretValue> command, CancellationToken _) => setSucceeds
                ? Result<SecretValue>.Succeeded(new SecretValue(command.SecretKey!, "stored"))
                : setCancels
                ? Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<SecretValue>()
                : Failure.From(ConnectionsResultCodes.ByName("CredentialsUndetermined"), ResultDetails.Create("name", "Warehouse", "reason", "the secret manager refused the write")));
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<Result>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Result>.Succeeded(Result.Succeeded()));

        var secrets = new Mock<ISecretManagerProvider>();
        secrets.Setup(p => p.Get(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ISecretManager>.Succeeded(manager.Object));

        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(IEffectiveSettingsProvider))).Returns(settings.Object);
        services.Setup(s => s.GetService(typeof(ISecretManagerProvider))).Returns(secrets.Object);
        services.Setup(s => s.GetService(typeof(IAuthenticationContextAccessor))).Returns(new AuthenticationContextAccessor());
        return (services.Object, manager);
    }

    // The platform's credential store (Store) and a second secret manager an administrator names. The external one is
    // registered only when asked, and reads succeed or fail as asked.
    private static (IServiceProvider Services, Mock<ISecretManager> Store, Mock<ISecretManager> External) ExternalServices(
        bool registered = true, bool readable = true, AuthenticationContextAccessor? accessor = null, Action<string, bool>? onLookup = null)
    {
        accessor ??= new AuthenticationContextAccessor();

        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<string>(SettingDefinitions.ConnectionCredentialSecretManager, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<string>>.Succeeded(StatedSetting<string>.Of(Store)));

        var store = new Mock<ISecretManager>();
        store.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ISecretManagerCommand<SecretValue> command, CancellationToken _) =>
                Result<SecretValue>.Succeeded(new SecretValue(command.SecretKey!, "stored")));
        store.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<Result>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Result>.Succeeded(Result.Succeeded()));

        var external = new Mock<ISecretManager>();
        external.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ISecretManagerCommand<SecretValue> command, CancellationToken _) => readable
                ? Result<SecretValue>.Succeeded(new SecretValue(command.SecretKey!, "kept elsewhere"))
                : Failure.From(ConnectionsResultCodes.ByName("CredentialsUndetermined"), ResultDetails.Create("name", "Warehouse")));

        var secrets = new Mock<ISecretManagerProvider>();
        secrets.Setup(p => p.Get(Store, It.IsAny<CancellationToken>()))
            .Callback(() => onLookup?.Invoke(Store, accessor.Current?.IsSystemContext ?? false))
            .ReturnsAsync(Result<ISecretManager>.Succeeded(store.Object));
        secrets.Setup(p => p.Get(ExternalManager, It.IsAny<CancellationToken>()))
            .Callback(() => onLookup?.Invoke(ExternalManager, accessor.Current?.IsSystemContext ?? false))
            .ReturnsAsync(
            registered
                ? Result<ISecretManager>.Succeeded(external.Object)
                : Failure.From(ConnectionsResultCodes.ByName("CredentialsUndetermined"), ResultDetails.Create("name", ExternalManager)));

        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(IEffectiveSettingsProvider))).Returns(settings.Object);
        services.Setup(s => s.GetService(typeof(ISecretManagerProvider))).Returns(secrets.Object);
        services.Setup(s => s.GetService(typeof(IAuthenticationContextAccessor))).Returns(accessor);
        return (services.Object, store, external);
    }

    private static Dictionary<string, string?> Kept() =>
        new() { [ConnectionCredentialProperties.SecretManager] = ExternalManager, [Field] = ExternalName };

    private static Dictionary<string, string?> Stored() =>
        new() { [ConnectionCredentialProperties.SecretManager] = Store, [Field] = MintedName };

    private static string? Code(Result result) => result.Code?.Name;

    // The code of the refusal message Prepare appends; its arguments do not change the code.
    private static string? ExternalCredentialUnavailableCode() =>
        ConnectionEndpointLog<ConnectionCredentialStoreTests>.ExternalCredentialUnavailable(NullLogger<ConnectionCredentialStoreTests>.Instance, "connection", "field", "manager", "reason").Code;

    [Fact]
    public void TheServerSetsTheCredentialFieldsAndTheSecretManagerAndNothingElse()
    {
        var sqlAuth = MsSqlAuthenticationTypes.ByName("SqlAuth");

        sqlAuth.IsServerSet(Field).ShouldBeTrue();
        sqlAuth.IsServerSet(ConnectionCredentialProperties.SecretManager).ShouldBeTrue();
        sqlAuth.IsServerSet("Username").ShouldBeFalse();
    }

    [Fact]
    public void ANewConnectionThatNamesASecretIsRefused()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { ["Username"] = "app", [Field] = "TokenSigningKey" });

        var result = ConnectionCredentialStore.RefuseCallerReferences(type.Object, before: null, connection, callerIsPlatformAdmin: false, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result).ShouldBe("CredentialReferenceReserved");
    }

    [Fact]
    public void ANewConnectionThatNamesASecretManagerIsRefused()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store });

        ConnectionCredentialStore.RefuseCallerReferences(type.Object, before: null, connection, callerIsPlatformAdmin: false, NullLogger.Instance)
            .IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void AnUpdateThatKeepsTheStoredReferencesIsAllowed()
    {
        var values = new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store, [Field] = MintedName };
        var (type, connection) = SqlAuthConnection(values);
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], values);

        ConnectionCredentialStore.RefuseCallerReferences(type.Object, before, connection, callerIsPlatformAdmin: false, NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AnUpdateThatPointsAStoredCredentialAtAnotherSecretIsRefused()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password],
            new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store, [Field] = MintedName });
        var (type, connection) = SqlAuthConnection(
            new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store, [Field] = "TokenSigningKey" });

        ConnectionCredentialStore.RefuseCallerReferences(type.Object, before, connection, callerIsPlatformAdmin: false, NullLogger.Instance)
            .IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task AConnectionIsCreatedAndEditedWithoutCredentialsAndReadsThemBackNotSet()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { ["Username"] = "app" });
        var (services, manager) = Services(Store);

        var created = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: false, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);
        var before = type.Object.CredentialSlots(connection, NullLogger<ConnectionCredentialStoreTests>.Instance).ShouldHaveSucceeded();
        var edited = await ConnectionCredentialStore.Prepare(
            type.Object, before, connection, credentials: null, callerIsPlatformAdmin: false, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        created.HasSucceeded(out var createdValue).ShouldBeTrue(created.CurrentMessage);
        edited.IsSuccess.ShouldBeTrue(edited.CurrentMessage);
        createdValue!.Written.ShouldBeEmpty();
        type.Object.CredentialSlots(connection, NullLogger<ConnectionCredentialStoreTests>.Instance).ShouldHaveSucceeded().IsSet(Field).ShouldBeFalse();
        manager.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnAdministratorWhoNamesASecretManagerAndNotEverySecretIsRefused()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = ExternalManager });
        var (services, _, _) = ExternalServices();

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: true, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        Code(result.WithoutValue()).ShouldBe("CredentialRequired");
    }

    [Fact]
    public async Task CredentialsMustNameExactlyTheFieldsTheMethodUses()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { ["Username"] = "app" });
        var (services, manager) = Services(Store);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { ["Password"] = "x" }, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialFieldsInvalid");
        manager.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NothingIsStoredWhenNoCredentialSecretManagerIsConfigured()
    {
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?> { ["Username"] = "app" });
        var (services, manager) = Services(credentialStore: string.Empty);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [Field] = "s3cret" }, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialStoreNotConfigured");
        manager.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StoringWritesTheValueUnderAServerChosenSecretAndPointsTheConnectionAtIt()
    {
        var values = new Dictionary<string, string?> { ["Username"] = "app" };
        var (type, connection) = SqlAuthConnection(values);
        var (services, manager) = Services(Store);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [Field] = "s3cret" }, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        values[ConnectionCredentialProperties.SecretManager].ShouldBe(Store);
        values[Field].ShouldStartWith("Connection-");
        ConnectionCredentialSecretName.IsStorable(values[Field]!).ShouldBeTrue();
        values[Field].ShouldNotBe("s3cret");
        resultValue!.Written.ShouldBe([new StoredSecret(Store, values[Field]!)]);
        manager.Verify(m => m.Execute(
            It.Is<ISecretManagerCommand<SecretValue>>(c => c.SecretKey == values[Field]), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReplacingACredentialRetiresTheSecretItReplaced()
    {
        var values = new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store, [Field] = "Connection.old.SecretKeyName" };
        var (type, connection) = SqlAuthConnection(values);
        var (services, _) = Services(Store);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [Field] = "n3w" }, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Retiring.ShouldBe([new StoredSecret(Store, "Connection.old.SecretKeyName")]);
        values[Field].ShouldNotBe("Connection.old.SecretKeyName");
    }

    [Fact]
    public async Task AFailedWriteLeavesTheConnectionPointingAtNothingNew()
    {
        var values = new Dictionary<string, string?> { ["Username"] = "app" };
        var (type, connection) = SqlAuthConnection(values);
        var (services, _) = Services(Store, setSucceeds: false);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [Field] = "s3cret" }, services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        values.ContainsKey(Field).ShouldBeFalse();
        type.Verify(t => t.BindCredentials(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<ILogger>()), Times.Never);
    }

    [Fact]
    public async Task BasicCredentialsAreStoredEachUnderItsOwnServerChosenNameWithItsValueAndAType()
    {
        var values = new Dictionary<string, string?> { ["BaseUrl"] = "https://example.com/api" };
        var (type, connection) = BasicConnection(values);
        var (services, manager) = Services(Store);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [UsernameField] = "u", [PasswordField] = "p" }, services,
            NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue();
        var commands = manager.Invocations.Select(invocation => invocation.Arguments[0]).OfType<SetSecretManagerCommand>().ToList();
        commands.Count.ShouldBe(2);
        commands.Single(command => command.SecretKey == values[UsernameField]).SecretValue.ShouldBe("u");
        commands.Single(command => command.SecretKey == values[PasswordField]).SecretValue.ShouldBe("p");
        values[UsernameField].ShouldEndWith("-" + UsernameField);
        values[PasswordField].ShouldEndWith("-" + PasswordField);
        commands.ShouldAllBe(command => command.SecretType == "ConnectionCredential");
    }

    [Fact]
    public async Task ACredentialTheStoreRefusesIsReportedAsTheStoreFailingNotAsABadRequest()
    {
        var values = new Dictionary<string, string?> { ["BaseUrl"] = "https://example.com/api" };
        var (type, connection) = BasicConnection(values);
        var (services, _) = Services(Store, setSucceeds: false);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [UsernameField] = "u", [PasswordField] = "p" }, services,
            NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialPersistFailed");
        (result.Code!.EventId / 10000).ShouldBe(7);
        var shown = result.Code.FormatClientMessage(result.Details);
        shown.ShouldNotBeNull();
        shown.ShouldContain("Warehouse");
        shown.ShouldContain(UsernameField);
        shown.ShouldContain(ConnectionsResultCodes.ByName("CredentialsUndetermined").Code);
    }

    [Fact]
    public async Task ACancelledWriteIsPassedUpAsTheCancelNotAsThePersistFailure()
    {
        var values = new Dictionary<string, string?> { ["BaseUrl"] = "https://example.com/api" };
        var (type, connection) = BasicConnection(values);
        var (services, _) = Services(Store, setSucceeds: false, setCancels: true);

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [UsernameField] = "u", [PasswordField] = "p" }, services,
            NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.HasSucceeded(out _).ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        values.ContainsKey(UsernameField).ShouldBeFalse();
    }

    [Fact]
    public async Task AStoreThatLogsACodedMessageInsteadOfReturningACodeStillShowsItsCode()
    {
        var message = new Mock<IGenericMessage>();
        message.SetupGet(m => m.Message).Returns("Secret value is required for SetSecret command");
        message.SetupGet(m => m.Code).Returns("MSSQL2-21007");
        var values = new Dictionary<string, string?> { ["BaseUrl"] = "https://example.com/api" };
        var (type, connection) = BasicConnection(values);
        var (services, manager) = Services(Store);
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(message.Object));

        var result = await ConnectionCredentialStore.Store(
            type.Object, connection, new Dictionary<string, string> { [UsernameField] = "u", [PasswordField] = "p" }, services,
            NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialPersistFailed");
        result.Code!.FormatClientMessage(result.Details).ShouldNotBeNull().ShouldContain("MSSQL2-21007");
        values.ContainsKey(UsernameField).ShouldBeFalse();
    }

    [Fact]
    public void SlotsReportWhichFieldsAreSetAndNeverAValue()
    {
        var slots = ConnectionCredentialSlots.From("Basic", [new("UsernameSecretName", "User name", secret: false), new("PasswordSecretName", "Password", secret: true)],
            new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = Store, ["UsernameSecretName"] = "Connection-0123456789abcdef0123456789abcdef-UsernameSecretName" });

        slots.SetFields.ShouldBe(["UsernameSecretName"]);
        slots.MissingFields.ShouldBe(["PasswordSecretName"]);
    }

    [Fact]
    public void TheNewCredentialCodesShowTheCallerWhy()
    {
        foreach (var name in new[] { "CredentialsUndetermined", "CredentialReferenceReserved", "CredentialFieldsInvalid", "CredentialRequired", "CredentialNotSet", "CredentialTestNotSupported", "CredentialPersistFailed", "CredentialFieldNameRefused",
            "CredentialsManagedExternally", "ExternalCredentialUnavailable", "CredentialReferenceAndValue", "ExternalSecretNameReserved" })
        {
            ConnectionsResultCodes.ByName(name).FormatClientMessage(ResultDetails.Create("name", "Warehouse"))
                .ShouldNotBeNullOrWhiteSpace(name);
        }
    }

    // ---- FDW-1327: an administrator names where credentials are kept ----

    [Fact]
    public void ASecretNotMintedByTheStoreIsKeptExternally()
    {
        ConnectionCredentialStore.IsExternal(ConnectionCredentialSlots.From("SqlAuth", [Password], Kept())).ShouldBeTrue();
        ConnectionCredentialStore.IsExternal(ConnectionCredentialSlots.From("SqlAuth", [Password], Kept()), Field).ShouldBeTrue();
        ConnectionCredentialStore.IsExternal(ConnectionCredentialSlots.From("SqlAuth", [Password], Stored())).ShouldBeFalse();
        ConnectionCredentialStore.IsExternal(ConnectionCredentialSlots.From("SqlAuth", [Password], new Dictionary<string, string?>())).ShouldBeFalse();
    }

    [Fact]
    public void AnAdministratorMayNameWhereCredentialsAreKept()
    {
        var (type, connection) = SqlAuthConnection(Kept());

        ConnectionCredentialStore.RefuseCallerReferences(type.Object, before: null, connection, callerIsPlatformAdmin: true, NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AnAdministratorMayNotNameASecretInTheFormTheStoreMints()
    {
        var (type, connection) = SqlAuthConnection(
            new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = ExternalManager, [Field] = MintedName });

        var result = ConnectionCredentialStore.RefuseCallerReferences(
            type.Object, before: null, connection, callerIsPlatformAdmin: true, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result).ShouldBe("ExternalSecretNameReserved");
    }

    [Fact]
    public void AnAdministratorMayKeepAMintedNameTheConnectionAlreadyHad()
    {
        var (type, connection) = SqlAuthConnection(Stored());
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Stored());

        ConnectionCredentialStore.RefuseCallerReferences(type.Object, before, connection, callerIsPlatformAdmin: true, NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ACallerWhoIsNotAnAdministratorMayNotChangeCredentialsKeptExternally()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Kept());
        var (type, connection) = SqlAuthConnection(
            new Dictionary<string, string?> { [ConnectionCredentialProperties.SecretManager] = ExternalManager, [Field] = "another-secret" });

        var result = ConnectionCredentialStore.RefuseCallerReferences(type.Object, before, connection, callerIsPlatformAdmin: false, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result).ShouldBe("CredentialsManagedExternally");
    }

    [Fact]
    public void ACallerWhoIsNotAnAdministratorMayNotClearCredentialsKeptExternally()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Kept());
        var (type, connection) = SqlAuthConnection(new Dictionary<string, string?>());

        var result = ConnectionCredentialStore.RefuseCallerReferences(type.Object, before, connection, callerIsPlatformAdmin: false, NullLogger.Instance);

        Code(result).ShouldBe("CredentialsManagedExternally");
    }

    [Fact]
    public async Task ACallerWhoIsNotAnAdministratorMayNotSendValuesForCredentialsKeptExternally()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Kept());
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, store, external) = ExternalServices();

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before, connection, new Dictionary<string, string> { [Field] = "s3cret" }, callerIsPlatformAdmin: false,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        Code(result.WithoutValue()).ShouldBe("CredentialsManagedExternally");
        store.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
        external.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnAdministratorMayNotNameWhereCredentialsAreKeptAndSendTheirValues()
    {
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, store, _) = ExternalServices();

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, new Dictionary<string, string> { [Field] = "s3cret" }, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        Code(result.WithoutValue()).ShouldBe("CredentialReferenceAndValue");
        store.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ACredentialAnAdministratorNamesIsCheckedAndNothingIsWrittenToThePlatformsStore()
    {
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, store, external) = ExternalServices();

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Written.ShouldBeEmpty();
        external.Verify(
            m => m.Execute(It.Is<ISecretManagerCommand<SecretValue>>(c => c.SecretKey == ExternalName), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheManagerAnAdministratorNamesIsLookedUpInTheCallersSessionAndTheServerSettingsInThePlatformsScope()
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        accessor.Current = caller.Object;
        var elevated = new Dictionary<string, bool>(StringComparer.Ordinal);
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, _, _) = ExternalServices(accessor: accessor, onLookup: (name, system) => elevated[name] = system);

        var checkedExternal = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);
        var (storedType, storedConnection) = SqlAuthConnection(new Dictionary<string, string?> { ["Username"] = "app" });
        var written = await ConnectionCredentialStore.Store(
            storedType.Object, storedConnection, new Dictionary<string, string> { [Field] = "s3cret" },
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        checkedExternal.IsSuccess.ShouldBeTrue();
        written.IsSuccess.ShouldBeTrue();
        elevated[ExternalManager].ShouldBeFalse("a manager an administrator names for one connection is the caller's to reach, not the platform's");
        elevated[Store].ShouldBeTrue("the manager the server setting names is the platform's own");
        accessor.Current.ShouldBeSameAs(caller.Object);
    }

    [Fact]
    public async Task ASecretManagerThatIsNotRegisteredIsRefusedBeforeAnythingIsSaved()
    {
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, _, _) = ExternalServices(registered: false);

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        // 2.0 (FDW-6064, FDW-7030): the failure the secret manager answered is passed up whole with Caused, keeping its code, and the
        // refusal is appended as the last message; internal rebuilt it as a new ExternalCredentialUnavailable failure (strict build r302).
        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialsUndetermined");
        result.Messages.Last().Code.ShouldBe(ExternalCredentialUnavailableCode());
    }

    [Fact]
    public async Task ASecretThatCannotBeReadIsRefusedBeforeAnythingIsSaved()
    {
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, _, _) = ExternalServices(readable: false);

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before: null, connection, credentials: null, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        // 2.0 (FDW-6064, FDW-7030): the failure the secret manager answered is passed up whole with Caused, keeping its code, and the
        // refusal is appended as the last message; internal rebuilt it as a new ExternalCredentialUnavailable failure (strict build r302).
        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialsUndetermined");
        result.Messages.Last().Code.ShouldBe(ExternalCredentialUnavailableCode());
    }

    // FDW-10708: when what the connection names now cannot be read, no secret is known to be unused.
    [Fact]
    public async Task WhenTheSlotsCannotBeReadAfterTheWriteTheOldSecretStaysAndTheNewOneIsDeleted()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Stored());
        var values = Stored();
        var (type, connection) = SqlAuthConnection(values);
        type.Setup(t => t.CredentialSlots(connection, It.IsAny<ILogger>()))
            .Returns(() => string.Equals(values[Field], MintedName, StringComparison.Ordinal)
                ? Result<ConnectionCredentialSlots>.Succeeded(ConnectionCredentialSlots.From("SqlAuth", [Password], values))
                : Failure.From(ConnectionsResultCodes.ByName("CredentialsUndetermined"), ResultDetails.Create("name", "Warehouse", "reason", "no method")));
        var (services, manager) = Services(Store);

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before, connection, new Dictionary<string, string> { [Field] = "n3w" }, callerIsPlatformAdmin: false,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("CredentialsUndetermined");
        manager.Verify(m => m.Execute(It.Is<ISecretManagerCommand<Result>>(c => c.SecretKey == MintedName), It.IsAny<CancellationToken>()), Times.Never);
        manager.Verify(m => m.Execute(It.Is<ISecretManagerCommand<Result>>(c => c.SecretKey == values[Field]), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AnAdministratorSwitchingToExternalCredentialsRetiresOnlyWhatTheStoreMinted()
    {
        var before = ConnectionCredentialSlots.From("SqlAuth", [Password], Stored());
        var (type, connection) = SqlAuthConnection(Kept());
        var (services, _, _) = ExternalServices();

        var result = await ConnectionCredentialStore.Prepare(
            type.Object, before, connection, credentials: null, callerIsPlatformAdmin: true,
            services, NullLogger<ConnectionCredentialStoreTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Retiring.ShouldBe([new StoredSecret(Store, MintedName)]);
    }
}
