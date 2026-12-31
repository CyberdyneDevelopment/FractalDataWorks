using System.Linq;
using Fdw.Services.Workspaces.Results;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-904: a code the workspace services refuse with must carry a failure severity. Failure.From makes a failure of any code, but
/// Succeeded given such a code by mistake would make a success; given a failure severity it answers the failure.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public class WorkspacesResultCodesTests
{
    [Fact]
    public void EveryWorkspaceCodeCarriesAFailureSeverity()
    {
        WorkspacesResultCodes.All()
            .Where(code => code.Severity.IsSuccess)
            .Select(code => code.Name)
            .ShouldBeEmpty();
    }
}
