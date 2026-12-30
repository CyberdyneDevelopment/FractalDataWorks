using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Counts the questions raised in the workspace that nobody has answered (FDW-8984).</summary>
[TypeOption(typeof(WorkspaceReadinessCounts), "OpenQuestions")]
[ExcludeFromCodeCoverage]
public sealed class OpenQuestionsWorkspaceReadinessCount : WorkspaceReadinessCountBase
{
    /// <summary>Initializes a new instance of the <see cref="OpenQuestionsWorkspaceReadinessCount"/> class.</summary>
    public OpenQuestionsWorkspaceReadinessCount()
        : base("OpenQuestions")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Count(
        IWorkspaceImplementationConfiguration workspace, WorkspaceReadinessResponse response, IServiceProvider services, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var questions = await services.GetRequiredService<IWorkspaceOpenQuestions>().RaisedIn(workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!questions.HasSucceeded(out var questionsValue)) return questions.PassUp();

        response.OpenQuestions = questionsValue!.Count;
        return Result.Succeeded();
    }
}
