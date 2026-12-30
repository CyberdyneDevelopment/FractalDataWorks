using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Content;

/// <summary>FDW-11040: a run that carries a person or roles runs only what it was started with.</summary>
public sealed class RunContentCheckTests
{
    private static readonly RunContentEntry Parent = new(RunContentKinds.Pipeline, Guid.Parse("11111111-0000-0000-0000-000000000001"), "Nightly", new string('a', 64));
    private static readonly RunContentEntry Child = new(RunContentKinds.Pipeline, Guid.Parse("11111111-0000-0000-0000-000000000002"), "Payroll", new string('b', 64));
    private static readonly GraphPipelineConfiguration Pipeline = new() { Id = Parent.Id, Name = Parent.Name };

    private readonly Mock<IPipelineClosures> _closures = new();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunWithRolesAndNoRecordOfItsContentIsRefused()
    {
        var judged = await Judge(Request(null, "DataWriter"));

        judged.CurrentMessage.ShouldNotBeNull().ShouldContain("no record of the content");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AChildChangedSinceTheRunWasStartedRefusesTheRun()
    {
        Holds(Parent, Child with { Fingerprint = new string('c', 64) });

        var judged = await Judge(Request([Parent, Child], "DataWriter"));

        judged.CurrentMessage.ShouldNotBeNull().ShouldContain("Payroll");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APipelineThatIsNotInTheListOfTheRunThatStartsItIsRefused()
    {
        Holds(Parent);

        var judged = await Judge(Request([Child], "DataWriter"));

        judged.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnUnchangedRunIsBuiltFromTheReadThatWasCompared()
    {
        Holds(Parent, Child);

        var judged = await Judge(Request([Parent, Child], "DataWriter"));

        judged.HasSucceeded(out var read).ShouldBeTrue(judged.CurrentMessage);
        read.ShouldNotBeNull().Read.ShouldBeSameAs(Pipeline);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunWithoutAPersonOrRolesIsNotCompared()
    {
        var judged = await Judge(Request(null));

        judged.IsSuccess.ShouldBeTrue(judged.CurrentMessage);
        _closures.VerifyNoOtherCalls();
    }

    private void Holds(params RunContentEntry[] content) =>
        _closures.Setup(c => c.Of(It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineClosure>.Succeeded(new PipelineClosure(content, [])));

    private async Task<Result<RunContentRead>> Judge(PipelineExecutionRequest request)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_closures.Object);
        services.AddSingleton<IAuthenticationContextAccessor>(new AuthenticationContextAccessor());
        await using var provider = services.BuildServiceProvider();
        return await PipelineRunContentCheck.Judge(
            provider, new Mock<IAuthenticationContext>().Object, request, Pipeline, NullLogger<RunContentCheckTests>.Instance, TestContext.Current.CancellationToken);
    }

    private static PipelineExecutionRequest Request(IReadOnlyList<RunContentEntry>? content, params string[] roles) => new()
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Parent.Id,
        PipelineName = Parent.Name,
        TriggerSource = "test",
        RunRoles = roles,
        Content = content,
    };
}
