using System;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.SecretManagers.Abstractions.Tests;

/// <summary>
/// FDW-9223: a service's secret reference is reserved to the platform administrator, and a reference no administrator stated is not read.
/// </summary>
public class SecretReferenceReservationTests
{
    private static readonly Guid Administrator = Guid.Parse("aaaaaaaa-1111-4222-8333-444444444444");
    private static readonly Guid EarlierAdministrator = Guid.Parse("bbbbbbbb-1111-4222-8333-444444444444");

    private static readonly SecretReference Stored = new("Main", "partner-hook");

    private sealed class StoredService : ISecretReference
    {
        public string? SecretManagerName { get; set; }

        public string? SecretKeyName { get; set; }

        public Guid? SecretReferenceStatedBy { get; set; }
    }

    private static string? Code(Result result) => result.Code?.Name;

    [Theory]
    [InlineData("Main", "Main", false)]
    [InlineData("Other", "Main", true)]
    [InlineData("Main", null, true)]
    [InlineData(null, "Main", false)]
    [InlineData("", "Main", false)]
    [InlineData(null, null, false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AValueIsAChoiceOnlyWhenItNamesSomethingOtherThanWhatWasStored(string? now, string? was, bool chosen)
    {
        SecretReferenceReservation.IsChosen(was, now).ShouldBe(chosen);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANewKeyIsReportedBeforeANewManager()
    {
        SecretReferenceReservation.Changed(Stored, new SecretReference("Other", "other-key")).ShouldBe(SecretReferenceReservation.KeyProperty);
        SecretReferenceReservation.Changed(Stored, new SecretReference("Other", "partner-hook")).ShouldBe(SecretReferenceReservation.ManagerProperty);
        SecretReferenceReservation.Changed(Stored, Stored).ShouldBeNull();
        SecretReferenceReservation.Changed(Stored, new SecretReference(null, null)).ShouldBeNull();
        SecretReferenceReservation.Changed(null, Stored).ShouldBe(SecretReferenceReservation.KeyProperty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ASecretReferenceStatedByARoleThatIsNotAPlatformAdministratorIsReserved()
    {
        var result = SecretReferenceReservation.Refuse("Hook", before: null, Stored, callerIsPlatformAdmin: false, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result).ShouldBe("SecretReferenceReserved");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ASecretReferenceStatedByAPlatformAdministratorIsKept()
    {
        SecretReferenceReservation.Refuse("Hook", before: null, Stored, callerIsPlatformAdmin: true, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AStoredSecretReferenceStatedAgainUnchangedOrClearedIsNotReserved()
    {
        SecretReferenceReservation.Refuse("Hook", Stored, Stored, callerIsPlatformAdmin: false, NullLogger.Instance).IsSuccess.ShouldBeTrue();
        SecretReferenceReservation.Refuse("Hook", Stored, new SecretReference(null, null), callerIsPlatformAdmin: false, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APlatformAdministratorWhoStatesTheSecretReferenceIsRecordedAsWhoStatedIt()
    {
        var result = SecretReferenceReservation.Attest("Hook", before: null, beforeStatedBy: null, Stored, callerIsPlatformAdmin: true, Administrator, NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ShouldBe(Administrator);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AnUnchangedSecretReferenceKeepsTheAdministratorWhoStatedItEarlier()
    {
        var result = SecretReferenceReservation.Attest("Hook", Stored, EarlierAdministrator, Stored, callerIsPlatformAdmin: false, callerId: null, NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ShouldBe(EarlierAdministrator);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AClearedSecretReferenceIsRecordedAsStatedByNoOne()
    {
        var result = SecretReferenceReservation.Attest("Hook", Stored, EarlierAdministrator, new SecretReference(null, null), callerIsPlatformAdmin: false, callerId: null, NullLogger.Instance);

        result.IsNone.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ASecretReferenceChangedByARoleThatIsNotAPlatformAdministratorIsReserved()
    {
        var result = SecretReferenceReservation.Attest(
            "Hook", Stored, EarlierAdministrator, new SecretReference("Other", "other-key"), callerIsPlatformAdmin: false, Guid.NewGuid(), NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("SecretReferenceReserved");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APlatformAdministratorWhoseRequestCarriesNoUserIdCannotStateASecretReference()
    {
        var result = SecretReferenceReservation.Attest("Hook", before: null, beforeStatedBy: null, Stored, callerIsPlatformAdmin: true, callerId: null, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result.WithoutValue()).ShouldBe("SecretReferenceCallerUnknown");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AStoredSecretReferenceNoPlatformAdministratorStatedIsNotRead()
    {
        var service = new StoredService { SecretManagerName = "Main", SecretKeyName = "partner-hook" };

        var result = SecretReferenceReservation.RefuseAtUse("Hook", service, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        Code(result).ShouldBe("SecretReferenceNotAttested");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AStoredSecretReferenceAPlatformAdministratorStatedIsRead()
    {
        var service = new StoredService { SecretManagerName = "Main", SecretKeyName = "partner-hook", SecretReferenceStatedBy = Administrator };

        SecretReferenceReservation.RefuseAtUse("Hook", service, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AServiceThatStatesNoSecretReferenceNeedsNoAttestation()
    {
        SecretReferenceReservation.RefuseAtUse("Hook", new StoredService(), NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }
}
