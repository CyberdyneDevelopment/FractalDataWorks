using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>
/// What connects a test project's generated tests (FDW-9694). The project declares exactly one public class that implements it, with a public
/// parameterless constructor. The package states no connection of its own.
/// </summary>
public interface IDataTestConnection
{
    /// <summary>Gives the context one scenario runs in.</summary>
    /// <param name="cancellationToken">A token that stops the call.</param>
    /// <returns>The context, or why there is none.</returns>
    Task<IGenericResult<DataTestRunContext>> Open(CancellationToken cancellationToken = default);
}
