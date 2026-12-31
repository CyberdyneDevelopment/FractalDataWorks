using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests;

/// <summary>Tests for the choice of a rule by its name: the run's own tenant's, then the platform's, and another tenant's only when nobody else has the name, so it can decline.</summary>
[Trait("Category", "Security")]
[Trait("Priority", "P0")]
public sealed class NotificationRuleTenancyTests
{
    private static readonly Guid Mine = Guid.Parse("0a000000-0000-7000-8000-000000000001");
    private static readonly Guid Theirs = Guid.Parse("0b000000-0000-7000-8000-000000000001");
    private static readonly Guid Others = Guid.Parse("0c000000-0000-7000-8000-000000000001");

    public static TheoryData<Guid[], Guid, int> Choices => new()
    {
        { [PlatformTenants.GlobalTenant, Mine, Theirs], Mine, 1 },
        { [Theirs, PlatformTenants.DefaultTenant], Mine, 1 },
        { [Theirs, PlatformTenants.GlobalTenant, Others], PlatformTenants.GlobalTenant, 1 },
        { [Theirs], Mine, 0 },
    };

    [Theory]
    [MemberData(nameof(Choices))]
    public void TheRunsOwnRuleComesFirstThenThePlatformsThenAnothers(Guid[] owners, Guid run, int chosen)
    {
        var rows = Rows(owners);

        Choose(rows, run).ShouldHaveSucceeded().ShouldBe(rows[chosen].Identifier("Id").ShouldNotBeNull());
    }

    [Fact]
    public void ANameNobodyHasIsNoValue() => Choose([], Mine).IsNone.ShouldBeTrue();

    [Fact]
    public void ANameThePlatformSharesTwiceIsAmbiguous()
        => Choose(Rows(PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant), Mine).Code.ShouldBe(ServicesResultCodes.ByName("ConfigurationNameAmbiguous"));

    private static Result<Guid> Choose(IReadOnlyList<ConfigurationRow> rows, Guid run)
        => NotificationRuleTenancy.Choose(rows, "ops-alerts", run, NullLogger<NotificationRuleTenancyTests>.Instance);

    private static List<ConfigurationRow> Rows(params Guid[] owners)
        => [.. owners.Select(owner => new ConfigurationRow(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = Guid.NewGuid(), ["TenantId"] = owner }))];
}
