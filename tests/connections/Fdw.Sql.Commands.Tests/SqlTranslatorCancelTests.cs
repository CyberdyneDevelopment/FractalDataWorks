using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Workspace.Commands;
using Fdw.Sql.Commands.Workspace.Translators;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SqlServer.Dac.Model;

namespace Fdw.Sql.Commands.Tests;

/// <summary>
/// FDW-7025: a cancel the workspace answers to a translator comes back from the translator's Execute as that cancel: not a failure of the command, and not a success.
/// The handler's lookup of a translator passes up the registry's answer the same way.
/// </summary>
public sealed class SqlTranslatorCancelTests
{
    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ApplyWorkspaceChangesPassesUpACancelledApply()
    {
        var workspace = new Mock<ISqlWorkspace>(MockBehavior.Strict);
        workspace
            .Setup(w => w.ApplyChanges(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IReadOnlyList<string>>());

        var result = await new ApplyWorkspaceChangesTranslator().Execute(new ApplyWorkspaceChangesCommand(), workspace.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }

    [Fact]
    public async Task RestoreSnapshotPassesUpACancelledRestore()
    {
        var workspace = new Mock<ISqlWorkspace>(MockBehavior.Strict);
        workspace.Setup(w => w.RestoreSnapshot("snapshot-1")).Returns(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<TSqlModel>());

        var result = await new RestoreSnapshotTranslator().Execute(
            new RestoreSnapshotCommand { SnapshotId = "snapshot-1" }, workspace.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }

    [Fact]
    public async Task TheHandlerPassesUpACancelledTranslatorLookup()
    {
        var registry = new Mock<ISqlTranslatorRegistry>(MockBehavior.Strict);
        registry.Setup(r => r.GetTranslator(It.IsAny<Type>())).Returns(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ISqlCommandTranslator>());
        var handler = new SqlCommandHandler(new Mock<ISqlWorkspace>(MockBehavior.Strict).Object, registry.Object);

        var result = await handler.Execute(new ApplyWorkspaceChangesCommand(), TestContext.Current.CancellationToken);

        ShouldBeTheCancel(result.WithoutValue());
    }
}
