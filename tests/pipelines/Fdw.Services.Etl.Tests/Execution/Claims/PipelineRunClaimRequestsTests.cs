using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Results.Testing;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution.Claims;

/// <summary>
/// FDW-6939 (slice 3 of FDW-6141): what a run claims in the operational database is what the scheduler works out for it (<see cref="PipelineRunClaim"/>) and the key its
/// pipeline states, mapped onto the keys the claim procedures compare: the cap of its pipeline and
/// the stated key, which always begins with the tenant's id; what the run writes is no part of it (FDW-9066). A run with no tenant cannot be claimed.
/// </summary>
public sealed class PipelineRunClaimRequestsTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Execution = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid Pipeline = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly PipelineRunLimitValues Limits = new(PerServer: 4, PerTenant: 2);
    private static readonly PipelineRunIdentity Run = new(Execution, Pipeline, "Chat", Tenant);

    private static PipelineExecutionRequest Request(Guid? tenant = null, IReadOnlyDictionary<string, object?>? parameters = null) => new()
    {
        ExecutionId = Execution,
        PipelineId = Pipeline,
        PipelineName = "Chat",
        TriggerSource = "Api",
        RunRoles = ["etl-runner"],
        TenantId = tenant ?? Tenant,
        Parameters = parameters,
    };

    private static Result<PipelineRunClaimRequest> Of(PipelineExecutionRequest request, PipelineRunClaim claim, string? template = null) =>
        PipelineRunClaimRequests.Of(request, claim, template, "Reference.Api", "b", NullLogger<PipelineRunClaimRequestsTests>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheRequestStatesTheRunItsPipelineTheTenantAndTheHostAndSlotThatClaimIt()
    {
        var made = Of(Request(), PipelineRunClaim.Of(Run, Limits, cap: null)).ShouldHaveSucceeded().ShouldNotBeNull();

        made.ExecutionId.ShouldBe(Execution);
        made.PipelineId.ShouldBe(Pipeline);
        made.TenantId.ShouldBe(Tenant);
        made.ExecutingHost.ShouldBe("Reference.Api");
        made.ExecutingSlot.ShouldBe("b");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheCapOfThePipelineIsAPipelineCapKeyNamingThePipelineWithItsLimit()
    {
        var claim = PipelineRunClaim.Of(Run, Limits, new PipelineRunCap($"pipeline/{Pipeline}", Limit: 3, RefusesWhenFull: false));

        var key = Of(Request(), claim).ShouldHaveSucceeded().ShouldNotBeNull().Keys.ShouldHaveSingleItem();

        key.Type.Name.ShouldBe("PipelineCap");
        key.ClaimKey.ShouldBe(Pipeline.ToString("D"));
        key.Cap.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedKeyIsTheTemplateExpandedOverTheRunsParametersAndBeginsWithTheTenant()
    {
        var parameters = new Dictionary<string, object?> { ["conversation"] = "c-9" };
        var claim = PipelineRunClaim.Of(Run, Limits, cap: null);

        var key = Of(Request(parameters: parameters), claim, "{{conversation}}").ShouldHaveSucceeded().ShouldNotBeNull().Keys.ShouldHaveSingleItem();

        key.Type.Name.ShouldBe("StatedKey");
        key.ClaimKey.ShouldBe($"{Tenant:D}:c-9");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARunThatStatesAKeyAndHasACapClaimsBothAndNothingItWrites()
    {
        var parameters = new Dictionary<string, object?> { ["conversation"] = "c-9" };
        var cap = new PipelineRunCap($"pipeline/{Pipeline}", Limit: 3, RefusesWhenFull: false);

        var made = Of(Request(parameters: parameters), PipelineRunClaim.Of(Run, Limits, cap), "{{conversation}}").ShouldHaveSucceeded().ShouldNotBeNull();

        made.Keys.Select(key => key.Type.Name).OrderBy(name => name, StringComparer.Ordinal).ShouldBe(["PipelineCap", "StatedKey"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARunThatStatesNoKeyAndHasNoCapClaimsNothing()
    {
        var made = Of(Request(), PipelineRunClaim.Of(Run, Limits, cap: null));

        made.HasSucceeded(out var madeValue).ShouldBeTrue(made.CurrentMessage);
        madeValue.ShouldNotBeNull().Keys.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedKeyWhoseParameterHasNoValueRefusesTheClaimWithTheTemplatesCode()
    {
        var made = Of(Request(), PipelineRunClaim.Of(Run, Limits, cap: null), "{{conversation}}");

        made.IsFailure.ShouldBeTrue();
        made.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60872");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARunWithNoTenantCannotBeClaimedAndIsRefusedWithItsCode()
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Execution, PipelineId = Pipeline, PipelineName = "Chat", TriggerSource = "Api", RunRoles = ["etl-runner"],
        };

        var made = Of(request, PipelineRunClaim.Of(Run, Limits, cap: null));

        made.IsFailure.ShouldBeTrue();
        made.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60871");
    }
}
