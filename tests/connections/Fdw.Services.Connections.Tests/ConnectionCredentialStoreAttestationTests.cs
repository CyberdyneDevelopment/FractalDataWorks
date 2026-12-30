using System;
using System.Collections.Generic;
using System.Text.Json;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Endpoints;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-9302: the create and update routes record which platform administrator stated a connection's external credential reference,
/// and only that administrator's own request writes it. A body's own stamp is never trusted, an update that does not state the
/// reference keeps what is stored, and an unstamped connection is stamped only by an administrator who states it again.
/// </summary>
public sealed class ConnectionCredentialStoreAttestationTests
{
    private static readonly Guid Admin = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Forged = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid Earlier = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    private const string Field = "SecretKeyName";
    private const string Manager = "CompanyVault";
    private const string External = "prod-warehouse-sql-password";
    private const string OtherExternal = "dev-warehouse-sql-password";
    private const string Minted = "Connection-0123456789abcdef0123456789abcdef-SecretKeyName";

    private static ConnectionCredentialSlots Slots(string? manager, string? key) => ConnectionCredentialSlots.From(
        "SqlAuth",
        [new ConnectionCredentialField(Field, "Password", secret: true)],
        new Dictionary<string, string?> { [Field] = key, [ConnectionCredentialProperties.SecretManager] = manager });

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AConnectionThatNamesNoExternalReferenceCarriesNoStamp()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", before: null, beforeStatedBy: Forged, Slots("MsSqlSecrets", Minted), statedByRequest: true,
            callerIsPlatformAdmin: true, Admin, NullLogger.Instance);

        stamp.HasSucceeded(out var stampValue).ShouldBeTrue(stamp.CurrentMessage);
        stampValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AnAdministratorWhoStatesAnExternalReferenceOnANewConnectionIsRecorded()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", before: null, beforeStatedBy: null, Slots(Manager, External), statedByRequest: true,
            callerIsPlatformAdmin: true, Admin, NullLogger.Instance);

        stamp.ShouldHaveSucceeded().ShouldBe(Admin);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AnAdministratorWhoChangesTheReferenceIsRecordedInPlaceOfTheEarlierOne()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: Earlier, Slots(Manager, OtherExternal), statedByRequest: true,
            callerIsPlatformAdmin: true, Admin, NullLogger.Instance);

        stamp.ShouldHaveSucceeded().ShouldBe(Admin);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AnAdministratorWhoStatesAnUnstampedReferenceAgainStampsIt()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: null, Slots(Manager, External), statedByRequest: true,
            callerIsPlatformAdmin: true, Admin, NullLogger.Instance);

        stamp.ShouldHaveSucceeded().ShouldBe(Admin);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AnAdministratorsUpdateThatDoesNotStateTheReferenceNeverStampsAnUnstampedOne()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: null, Slots(Manager, External), statedByRequest: false,
            callerIsPlatformAdmin: true, Admin, NullLogger.Instance);

        stamp.HasSucceeded(out var stampValue).ShouldBeTrue(stamp.CurrentMessage);
        stampValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AnUpdateThatDoesNotStateTheReferenceKeepsTheStoredStamp()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: Earlier, Slots(Manager, External), statedByRequest: false,
            callerIsPlatformAdmin: false, Admin, NullLogger.Instance);

        stamp.ShouldHaveSucceeded().ShouldBe(Earlier);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void ATenantWhoNamesTheStoredReferenceAgainDoesNotStampItAndKeepsTheStoredStamp()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: null, Slots(Manager, External), statedByRequest: true,
            callerIsPlatformAdmin: false, Forged, NullLogger.Instance);

        stamp.HasSucceeded(out var stampValue).ShouldBeTrue(stamp.CurrentMessage);
        stampValue.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void ATenantWhoChangesTheReferenceIsRefused()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", Slots(Manager, External), beforeStatedBy: Earlier, Slots(Manager, OtherExternal), statedByRequest: true,
            callerIsPlatformAdmin: false, Forged, NullLogger.Instance);

        stamp.IsFailure.ShouldBeTrue();
        stamp.Code!.Name.ShouldBe("CredentialReferenceReserved");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void ATenantWhoStatesAnExternalReferenceOnANewConnectionIsRefused()
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", before: null, beforeStatedBy: null, Slots(Manager, External), statedByRequest: true,
            callerIsPlatformAdmin: false, Forged, NullLogger.Instance);

        stamp.Code!.Name.ShouldBe("CredentialReferenceReserved");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void AnAdministratorTheContextCannotNameIsRefused(string? callerId)
    {
        var stamp = ConnectionCredentialStore.Attest(
            "Warehouse", before: null, beforeStatedBy: null, Slots(Manager, External), statedByRequest: true,
            callerIsPlatformAdmin: true, callerId is null ? null : Guid.Parse(callerId), NullLogger.Instance);

        stamp.IsFailure.ShouldBeTrue();
        stamp.Code!.Name.ShouldBe("SecretReferenceCallerUnknown");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void AStampTheBodyCarriesIsReplacedByTheOneTheRequestEarned()
    {
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupProperty(c => c.SecretReferenceStatedBy, Forged);
        connection.SetupGet(c => c.Name).Returns("Warehouse");
        var type = new Mock<IConnectionType>();
        type.Setup(t => t.CredentialSlots(connection.Object, It.IsAny<ILogger>()))
            .Returns(Result<ConnectionCredentialSlots>.Succeeded(Slots(Manager, External)));

        var stamped = ConnectionCredentialStore.Stamp(
            "Warehouse", type.Object, Slots(Manager, External), beforeStatedBy: Earlier, connection.Object, statedByRequest: false,
            callerIsPlatformAdmin: false, Forged, NullLogger.Instance);

        stamped.IsSuccess.ShouldBeTrue(stamped.CurrentMessage);
        connection.Object.SecretReferenceStatedBy.ShouldBe(Earlier);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SecretReference")]
    public void ARefusedRequestLeavesTheConnectionsStampAlone()
    {
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupProperty(c => c.SecretReferenceStatedBy, null);
        connection.SetupGet(c => c.Name).Returns("Warehouse");
        var type = new Mock<IConnectionType>();
        type.Setup(t => t.CredentialSlots(connection.Object, It.IsAny<ILogger>()))
            .Returns(Result<ConnectionCredentialSlots>.Succeeded(Slots(Manager, External)));

        var stamped = ConnectionCredentialStore.Stamp(
            "Warehouse", type.Object, before: null, beforeStatedBy: null, connection.Object, statedByRequest: true,
            callerIsPlatformAdmin: false, Forged, NullLogger.Instance);

        stamped.IsFailure.ShouldBeTrue();
        connection.Object.SecretReferenceStatedBy.ShouldBeNull();
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "SecretReference")]
    [InlineData("""{"authentication":{"SecretKeyName":"x"}}""", true)]
    [InlineData("""{"authentication":{"secretmanagername":"x"}}""", true)]
    [InlineData("""{"description":"only this"}""", false)]
    [InlineData("""{"items":[{"SecretKeyName":"x"}]}""", true)]
    public void ABodyStatesTheReferenceWhenItNamesAFieldOfItWhateverItsValue(string json, bool names)
    {
        using var body = JsonDocument.Parse(json);

        ConnectionRequestBody.Names(body.RootElement, [Field, ConnectionCredentialProperties.SecretManager]).ShouldBe(names);
    }
}
