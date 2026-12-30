using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Workspace.Roslyn;
using Shouldly;
using Xunit;

namespace Fdw.Roslyn.Commands.Tests.Workspace;

/// <summary>
/// The answer of a new session whose save did not succeed (FDW-10751).
/// </summary>
public sealed class SessionCreateSaveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fdw-session-create-tests-").FullName;

    private static RoslynSessionManager Manager(Result<bool> saved)
    {
        var workspace = new Mock<IRoslynWorkspace>();
        workspace.Setup(w => w.GetAllProjects()).Returns([]);
        workspace.Setup(w => w.GetLoadedProjects()).Returns([]);
        workspace.Setup(w => w.ExcludePatterns).Returns([]);
        var workspaces = new Mock<IRoslynWorkspaceFactory>();
        workspaces.Setup(w => w.CreateFromSolution(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(workspace.Object);
        var store = new Mock<ISessionStore>();
        store.Setup(s => s.SaveSession(It.IsAny<PersistedSession>(), It.IsAny<CancellationToken>())).ReturnsAsync(saved);
        var index = new Mock<IProjectIndexStore>();
        index.Setup(i => i.SaveIndex(It.IsAny<string>(), It.IsAny<ProjectSessionIndex>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));
        return new RoslynSessionManager(workspaces.Object, store.Object, index.Object, logger: null, sleepTimeout: TimeSpan.MaxValue);
    }

    private string Solution()
    {
        var path = Path.Combine(_folder, "Any.slnx");
        File.WriteAllText(path, "<Solution />");
        return path;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACancelledSavePassesUpAndLeavesNoSessionOpen()
    {
        using var manager = Manager(Cancelled.From(new GenericMessage("the save was cancelled")));

        var created = await manager.CreateSession(Solution(), "any", cancellationToken: TestContext.Current.CancellationToken);

        created.IsCancelled.ShouldBeTrue(created.CurrentMessage);
        manager.ListActiveSessions().ShouldBeEmpty();
        manager.ActiveSessionId.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedSaveIsReportedBesideTheOpenSession()
    {
        using var manager = Manager(Failure.From(new GenericMessage("the disk is full")));

        var created = await manager.CreateSession(Solution(), "any", cancellationToken: TestContext.Current.CancellationToken);

        created.HasSucceeded(out var session).ShouldBeTrue(created.CurrentMessage);
        manager.ActiveSessionId.ShouldBe(session.ShouldNotBeNull().Id);
        created.Messages.Select(message => message.Message).ShouldContain("the disk is full");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
