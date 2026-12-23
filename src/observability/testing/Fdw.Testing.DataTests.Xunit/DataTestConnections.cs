using System;
using System.Linq;
using System.Reflection;
using Fdw.Results;
using Fdw.Testing.DataTests.Xunit.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>Finds the one connection class of a test assembly.</summary>
internal static class DataTestConnections
{
    public static IGenericResult<IDataTestConnection> Of(Assembly tests, ILogger logger)
    {
        var declared = tests.GetExportedTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IDataTestConnection).IsAssignableFrom(type))
            .ToList();
        if (declared.Count == 0)
            return GenericResult<IDataTestConnection>.Failure(DataTestXunitLog.NoConnection(logger, tests.GetName().Name ?? string.Empty));
        if (declared.Count > 1)
            return GenericResult<IDataTestConnection>.Failure(DataTestXunitLog.SeveralConnections(
                logger, tests.GetName().Name ?? string.Empty, string.Join(", ", declared.Select(type => type.FullName))));
        if (declared[0].GetConstructor(Type.EmptyTypes) is not { } constructor)
            return GenericResult<IDataTestConnection>.Failure(DataTestXunitLog.ConnectionNotMade(logger, declared[0].FullName ?? string.Empty));

        return GenericResult<IDataTestConnection>.Success((IDataTestConnection)constructor.Invoke(null));
    }
}
