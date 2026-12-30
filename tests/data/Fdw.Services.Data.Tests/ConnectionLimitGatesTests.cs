using System;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Limits;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-9318: a connection's name is unique only within a tenant, so two tenants may each hold a connection of one name. The
/// buckets and the gates were kept by that name, so the second tenant drew from the first's and was sized by the first's limits.
/// They are kept per limit of a connection row, and a limit is read at use.
/// </summary>
public sealed class ConnectionLimitGatesTests
{
    private static readonly Guid ConnectionOfTenantA = new("aaaaaaaa-0000-4000-8000-00000000000a");
    private static readonly Guid ConnectionOfTenantB = new("bbbbbbbb-0000-4000-8000-00000000000b");
    private static readonly Guid LimitOfTenantA = new("aaaaaaaa-1111-4000-8000-00000000000a");
    private static readonly Guid LimitOfTenantB = new("bbbbbbbb-1111-4000-8000-00000000000b");

    private sealed class StatedLimit : ConnectionLimitConfiguration
    {
        public StatedLimit(Guid connectionId, Guid limitId)
        {
            ConnectionConfigurationId = connectionId;
            Id = limitId;
            Name = "partner-api";
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TwoTenantsConnectionsOfOneNameDrawFromTwoBuckets()
    {
        var gates = new ConnectionLimitGates();
        var tenantA = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);
        var tenantB = new StatedLimit(ConnectionOfTenantB, LimitOfTenantB);

        // Tenant A spends its one token; tenant B's bucket is still full.
        gates.TryTake(tenantA, 1, 1, out _).ShouldBeTrue();
        gates.TryTake(tenantA, 1, 1, out _).ShouldBeFalse();
        gates.TryTake(tenantB, 1, 1, out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TwoTenantsConnectionsOfOneNameHoldTwoGates()
    {
        var gates = new ConnectionLimitGates();
        var tenantA = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);
        var tenantB = new StatedLimit(ConnectionOfTenantB, LimitOfTenantB);

        var gateOfA = gates.Gate(tenantA, 1);
        gateOfA.Wait(0, TestContext.Current.CancellationToken).ShouldBeTrue();

        // Tenant A holds its only slot; tenant B's gate is a gate of its own and is free.
        gates.Gate(tenantA, 1).ShouldBeSameAs(gateOfA);
        gates.Gate(tenantB, 1).ShouldNotBeSameAs(gateOfA);
        gates.Gate(tenantB, 1).Wait(0, TestContext.Current.CancellationToken).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TheSecondTenantIsSizedByItsOwnLimitNotTheFirstsOfTheSameName()
    {
        var gates = new ConnectionLimitGates();
        gates.Gate(new StatedLimit(ConnectionOfTenantA, LimitOfTenantA), 1).CurrentCount.ShouldBe(1);

        gates.Gate(new StatedLimit(ConnectionOfTenantB, LimitOfTenantB), 3).CurrentCount.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AChangedRateAppliesOnTheNextCall()
    {
        var gates = new ConnectionLimitGates();
        var limit = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);
        gates.TryTake(limit, 1, 1, out _).ShouldBeTrue();
        gates.TryTake(limit, 1, 1, out _).ShouldBeFalse();

        // The limit now states three a second: the next call is held to that bucket, which starts full.
        gates.TryTake(limit, 3, 3, out var tokensLeft).ShouldBeTrue();
        tokensLeft.ShouldBeGreaterThan(1.5);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AChangedConcurrencyAppliesOnTheNextCall()
    {
        var gates = new ConnectionLimitGates();
        var limit = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);
        var held = gates.Gate(limit, 1);
        held.Wait(0, TestContext.Current.CancellationToken).ShouldBeTrue();

        var widened = gates.Gate(limit, 2);

        widened.ShouldNotBeSameAs(held);
        widened.CurrentCount.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void ALimitAtTheSameNumbersKeepsItsEntry()
    {
        var gates = new ConnectionLimitGates();
        var limit = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);

        gates.Gate(limit, 2).ShouldBeSameAs(gates.Gate(limit, 2));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void TwoLimitsOfOneConnectionAreTwoBudgets()
    {
        var gates = new ConnectionLimitGates();
        var first = new StatedLimit(ConnectionOfTenantA, LimitOfTenantA);
        var second = new StatedLimit(ConnectionOfTenantA, LimitOfTenantB);

        gates.TryTake(first, 1, 1, out _).ShouldBeTrue();
        gates.TryTake(first, 1, 1, out _).ShouldBeFalse();
        gates.TryTake(second, 1, 1, out _).ShouldBeTrue();
        ConnectionLimitGates.KeyOf(first).ShouldNotBe(ConnectionLimitGates.KeyOf(second));
    }
}
