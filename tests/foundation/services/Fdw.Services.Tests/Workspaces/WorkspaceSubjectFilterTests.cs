using System;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-8984: a read of notes or documents states a subject as a kind and an id together, or states none.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceSubjectFilterTests
{
    [Fact]
    public void ABothStatedSubjectIsStated()
    {
        var judged = WorkspaceSubjectFilter.Stated("Reporting", "DataSet", Guid.NewGuid(), NullLogger.Instance);

        judged.IsSuccess.ShouldBeTrue();
        judged.ShouldHaveSucceeded().ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ANeitherStatedSubjectIsNotStated(string? kind)
    {
        var judged = WorkspaceSubjectFilter.Stated("Reporting", kind, null, NullLogger.Instance);

        judged.IsSuccess.ShouldBeTrue();
        judged.ShouldHaveSucceeded().ShouldBeFalse();
    }

    [Fact]
    public void AKindWithoutAnIdIsRefusedAndTheIdIsNamedAsMissing()
    {
        var judged = WorkspaceSubjectFilter.Stated("Reporting", "DataSet", null, NullLogger.Instance);

        judged.IsSuccess.ShouldBeFalse();
        judged.Code.ShouldBeOfType<WorkspaceSubjectFilterIncompleteCode>();
        judged.CurrentMessage!.ShouldContain("subject id");
    }

    [Fact]
    public void AnIdWithoutAKindIsRefusedAndTheKindIsNamedAsMissing()
    {
        var judged = WorkspaceSubjectFilter.Stated("Reporting", null, Guid.NewGuid(), NullLogger.Instance);

        judged.IsSuccess.ShouldBeFalse();
        judged.Code.ShouldBeOfType<WorkspaceSubjectFilterIncompleteCode>();
        judged.CurrentMessage!.ShouldContain("subject kind");
    }
}
