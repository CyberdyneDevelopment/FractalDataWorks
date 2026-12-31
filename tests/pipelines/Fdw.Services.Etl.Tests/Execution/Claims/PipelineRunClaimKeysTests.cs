using System;
using System.Linq;
using Fdw.Results.Testing;
using Fdw.Services.Etl.Execution.Claims;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution.Claims;

/// <summary>
/// FDW-6629: the keys a run claims. A stated key always begins with the tenant's id, so no template can leave the tenant out and two tenants never meet on the same text; a write key is the
/// address of what the run writes; a cap key names the pipeline. A key built from a missing part is a coded failure and is never completed with a guess.
/// </summary>
public sealed class PipelineRunClaimKeysTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid OtherTenant = Guid.Parse("22222222-0000-0000-0000-000000000003");
    private static readonly Guid Pipeline = Guid.Parse("44444444-0000-0000-0000-000000000004");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedKeyBeginsWithTheTenantsIdWhateverTheTemplateSays()
    {
        var key = PipelineRunClaimKeys.Stated(Tenant, "order-17", NullLogger<PipelineRunClaimKeysTests>.Instance);

        key.HasSucceeded(out var keyValue).ShouldBeTrue(key.CurrentMessage);
        keyValue.ShouldNotBeNull().Type.Name.ShouldBe("StatedKey");
        keyValue.ClaimKey.ShouldBe($"{Tenant:D}:order-17");
        keyValue.Cap.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TwoTenantsWithTheSameTextHaveDifferentKeysAndOneTenantsSameTextIsTheSameKey()
    {
        var first = PipelineRunClaimKeys.Stated(Tenant, "order-17", NullLogger<PipelineRunClaimKeysTests>.Instance).ShouldHaveSucceeded().ShouldNotBeNull();
        var again = PipelineRunClaimKeys.Stated(Tenant, "order-17", NullLogger<PipelineRunClaimKeysTests>.Instance).ShouldHaveSucceeded().ShouldNotBeNull();
        var other = PipelineRunClaimKeys.Stated(OtherTenant, "order-17", NullLogger<PipelineRunClaimKeysTests>.Instance).ShouldHaveSucceeded().ShouldNotBeNull();

        again.ClaimKey.ShouldBe(first.ClaimKey);
        other.ClaimKey.ShouldNotBe(first.ClaimKey);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("")]
    [InlineData("   ")]
    public void AStatedKeyWithNoTextIsRefusedWithItsCode(string text)
    {
        var key = PipelineRunClaimKeys.Stated(Tenant, text, NullLogger<PipelineRunClaimKeysTests>.Instance);

        key.IsFailure.ShouldBeTrue();
        key.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60861");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedKeyForNoTenantIsRefusedWithItsCode()
    {
        var key = PipelineRunClaimKeys.Stated(Guid.Empty, "order-17", NullLogger<PipelineRunClaimKeysTests>.Instance);

        key.IsFailure.ShouldBeTrue();
        key.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60862");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheKeyAPipelineStatesIsReadBackFromItsTenantsStatedKeyAndFromNoOthers()
    {
        var stored = PipelineRunClaimKeys.Stated(Tenant, "chat:order-17", NullLogger<PipelineRunClaimKeysTests>.Instance).ShouldHaveSucceeded().ShouldNotBeNull().ClaimKey;

        PipelineRunClaimKeys.TextOf(Tenant, stored, NullLogger<PipelineRunClaimKeysTests>.Instance).ShouldHaveSucceeded().ShouldBe("chat:order-17");
        var other = PipelineRunClaimKeys.TextOf(OtherTenant, stored, NullLogger<PipelineRunClaimKeysTests>.Instance);
        other.IsFailure.ShouldBeTrue();
        other.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60882");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ACapKeyNamesThePipelineAndStatesHowManyRunsMayBeClaimed()
    {
        var key = PipelineRunClaimKeys.PipelineCap(Pipeline, 3, NullLogger<PipelineRunClaimKeysTests>.Instance);

        key.HasSucceeded(out var keyValue).ShouldBeTrue(key.CurrentMessage);
        keyValue.ShouldNotBeNull().Type.Name.ShouldBe("PipelineCap");
        keyValue.ClaimKey.ShouldBe(Pipeline.ToString("D"));
        keyValue.Cap.ShouldBe(3);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(0)]
    [InlineData(-1)]
    public void ACapBelowOneIsRefusedWithItsCode(int cap)
    {
        var key = PipelineRunClaimKeys.PipelineCap(Pipeline, cap, NullLogger<PipelineRunClaimKeysTests>.Instance);

        key.IsFailure.ShouldBeTrue();
        key.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60864");
    }
}
