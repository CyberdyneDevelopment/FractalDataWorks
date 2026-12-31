using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>Refuses a save that would put another person's rights behind new content (FDW-11040).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRunContentSaveGate
{
    /// <summary>Judges a change.</summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the change may not be made.</returns>
    Task<Result> Admits(RunContentChange change, CancellationToken cancellationToken = default);
}
