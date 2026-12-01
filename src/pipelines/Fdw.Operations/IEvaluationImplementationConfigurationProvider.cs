using Fdw.Operations.Configuration;
using Fdw.Services.Abstractions;

namespace Fdw.Operations;

/// <summary>Reads and writes what an evaluation carries (FDW-3936).</summary>
public interface IEvaluationImplementationConfigurationProvider
    : IImplementationConfigurationProvider<IEvaluationImplementationConfiguration>
{
}
