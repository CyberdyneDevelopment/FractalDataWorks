using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Tenants.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>
/// FDW-6830: feature switches, legal holds, retention policies and the retention job hand a dependency's cancel up as a cancel
/// (Status.IsFailure false, result code 10010), never as WriteFailed, ReadFailed or a document counted as ended.
/// </summary>
public sealed class MultitenancyCancelTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly FeatureTables FeatureTable = new("PlatformConfiguration", "tenant", "TenantFeatures", "OrganizationFeatures");
    private static readonly RetentionTables RetentionTable = new("PlatformConfiguration", "tenant", "RetentionPolicy", "LegalHold");

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static IConfigurationGatewayProvider GatewayAnswering(Result<IConfigurationGateway> answer)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(answer);
        return gateways.Object;
    }

    private static Mock<IConfigurationGateway> Gateway()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<TenantFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantFeatureRow>>.Succeeded([]));
        gateway.Setup(g => g.Execute<IEnumerable<OrganizationFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<OrganizationFeatureRow>>.Succeeded([]));
        gateway.Setup(g => g.Execute<IEnumerable<LegalHoldRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<LegalHoldRow>>.Succeeded([]));
        gateway.Setup(g => g.Execute<IEnumerable<RetentionPolicyRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<RetentionPolicyRow>>.Succeeded([]));
        return gateway;
    }

    private static void WriteCancelled(Mock<IConfigurationGateway> gateway)
        => gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<int>());

    // ----- FeatureEnablement -----

    private static FeatureEnablement Features(IConfigurationGatewayProvider gateways)
        => new(gateways, FeatureTable, RetentionTestScope.Scope(true).Object, RetentionTestScope.Authority(true).Object, NullLogger<FeatureEnablement>.Instance);

    [Fact]
    public async Task ATenantsFeaturesWhoseGatewayWasCancelledPassTheCancelUp()
    {
        var features = Features(GatewayAnswering(Cancelled<IConfigurationGateway>()));

        var states = await features.ForTenant(Tenant, TestContext.Current.CancellationToken);

        ShouldBeCancelled(states.WithoutValue());
    }

    [Fact]
    public async Task AnOrganizationsFeaturesWhoseGatewayWasCancelledPassTheCancelUp()
    {
        var features = Features(GatewayAnswering(Cancelled<IConfigurationGateway>()));

        var states = await features.ForOrganization(Finance, TestContext.Current.CancellationToken);

        ShouldBeCancelled(states.WithoutValue());
    }

    [Fact]
    public async Task SwitchingATenantsFeatureWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var gateway = Gateway();
        WriteCancelled(gateway);
        var features = Features(GatewayAnswering(Result<IConfigurationGateway>.Succeeded(gateway.Object)));

        var switched = await features.SetForTenant(Tenant, "Documents", true, TestContext.Current.CancellationToken);

        ShouldBeCancelled(switched.WithoutValue());
    }

    [Fact]
    public async Task SwitchingAnOrganizationsFeatureWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var gateway = Gateway();
        gateway.Setup(g => g.Execute<IEnumerable<TenantFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantFeatureRow>>.Succeeded([new TenantFeatureRow { Id = Guid.NewGuid(), TenantId = Tenant, Feature = "Documents" }]));
        WriteCancelled(gateway);
        var features = Features(GatewayAnswering(Result<IConfigurationGateway>.Succeeded(gateway.Object)));

        var switched = await features.SetForOrganization(Finance, "Documents", true, TestContext.Current.CancellationToken);

        ShouldBeCancelled(switched.WithoutValue());
    }

    // ----- LegalHolds -----

    private static LegalHolds Holds(IConfigurationGatewayProvider gateways)
        => new(gateways, RetentionTable, RetentionTestScope.Scope(true).Object, NullLogger<LegalHolds>.Instance);

    [Fact]
    public async Task ListingHoldsWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var listed = await Holds(GatewayAnswering(Cancelled<IConfigurationGateway>())).List(Finance, false, TestContext.Current.CancellationToken);

        ShouldBeCancelled(listed.WithoutValue());
    }

    [Fact]
    public async Task PlacingAHoldWhoseGatewayWasCancelledOnTheWritePassesTheCancelUp()
    {
        var gateway = Gateway();
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.SetupSequence(g => g.Get("PlatformConfiguration"))
            .Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object))
            .Returns(Cancelled<IConfigurationGateway>());

        var placed = await Holds(gateways.Object).Place(Finance, "contracts/acme.pdf", "Litigation", "user-1", TestContext.Current.CancellationToken);

        ShouldBeCancelled(placed.WithoutValue());
    }

    [Fact]
    public async Task PlacingAHoldWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var gateway = Gateway();
        WriteCancelled(gateway);

        var placed = await Holds(GatewayAnswering(Result<IConfigurationGateway>.Succeeded(gateway.Object)))
            .Place(Finance, "contracts/acme.pdf", "Litigation", "user-1", TestContext.Current.CancellationToken);

        ShouldBeCancelled(placed.WithoutValue());
    }

    [Fact]
    public async Task LiftingAHoldWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var gateway = Gateway();
        gateway.Setup(g => g.Execute<IEnumerable<LegalHoldRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<LegalHoldRow>>.Succeeded([
                new LegalHoldRow
                {
                    Id = Guid.NewGuid(), TenantId = Tenant, OrganizationId = Finance, DocumentId = "contracts/acme.pdf", Reason = "Litigation",
                    PlacedBy = "user-1", PlacedAt = DateTimeOffset.UtcNow.AddDays(-3),
                },
            ]));
        WriteCancelled(gateway);

        var lifted = await Holds(GatewayAnswering(Result<IConfigurationGateway>.Succeeded(gateway.Object)))
            .Lift(Finance, "contracts/acme.pdf", "user-2", TestContext.Current.CancellationToken);

        ShouldBeCancelled(lifted.WithoutValue());
    }

    // ----- RetentionPolicies -----

    private static RetentionPolicies Policies(IConfigurationGatewayProvider gateways)
        => new(gateways, RetentionTable, RetentionTestScope.Scope(true).Object, new Mock<IRetainedDocuments>(MockBehavior.Strict).Object, NullLogger<RetentionPolicies>.Instance);

    [Fact]
    public async Task RemovingAPolicyWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var removed = await Policies(GatewayAnswering(Cancelled<IConfigurationGateway>())).Remove(Finance, "Contract", TestContext.Current.CancellationToken);

        ShouldBeCancelled(removed);
    }

    [Fact]
    public async Task RemovingAPolicyWhoseDeleteWasCancelledPassesTheCancelUp()
    {
        var gateway = Gateway();
        gateway.Setup(g => g.Execute<IEnumerable<RetentionPolicyRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<RetentionPolicyRow>>.Succeeded([
                new RetentionPolicyRow
                {
                    Id = Guid.NewGuid(), TenantId = Tenant, OrganizationId = Finance, DocumentType = "Contract", PeriodYears = 3, StartField = "SignedDate", EndAction = "Delete",
                },
            ]));
        WriteCancelled(gateway);

        var removed = await Policies(GatewayAnswering(Result<IConfigurationGateway>.Succeeded(gateway.Object)))
            .Remove(Finance, "Contract", TestContext.Current.CancellationToken);

        ShouldBeCancelled(removed);
    }

    // ----- RetentionKeeper -----

    [Fact]
    public async Task ADocumentWhoseEndWasCancelledIsNotCountedAsEnded()
    {
        var policies = new Mock<IRetentionPolicies>(MockBehavior.Strict);
        policies.Setup(p => p.List(Finance, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<RetentionPolicy>>.Succeeded([new RetentionPolicy(Guid.NewGuid(), Finance, "Contract", 7, 0, 0, "SignedDate", "Delete")]));
        var holds = new Mock<ILegalHolds>(MockBehavior.Strict);
        holds.Setup(h => h.HeldDocuments(Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ISet<string>>.Succeeded(new HashSet<string>(StringComparer.Ordinal)));
        var retained = new Mock<IRetainedDocuments>(MockBehavior.Strict);
        retained.Setup(d => d.List(Tenant, Finance, "Contract", It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<RetainedDocument>>.Succeeded([new RetainedDocument("old.pdf", "Contract", new Dictionary<string, DateTimeOffset> { ["SignedDate"] = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero) })]));
        retained.Setup(d => d.End(Tenant, Finance, It.IsAny<RetainedDocument>(), "Delete", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
        var keeper = new RetentionKeeper(policies.Object, holds.Object, retained.Object, RetentionTestScope.Scope(true).Object, NullLogger<RetentionKeeper>.Instance);

        var report = await keeper.Run(Finance, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), TestContext.Current.CancellationToken);

        report.HasSucceeded(out var reportValue).ShouldBeTrue();
        reportValue!.Ended.ShouldBeEmpty();
        reportValue.Failed.Select(outcome => outcome.DocumentId).ShouldBe(["old.pdf"]);
    }
}
