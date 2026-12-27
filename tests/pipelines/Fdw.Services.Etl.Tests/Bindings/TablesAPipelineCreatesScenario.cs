using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What one scenario of TablesAPipelineCreates.feature holds (FDW-7988): the caller's world as the start check reads it, and the start's answer.</summary>
internal sealed class TablesAPipelineCreatesScenario
{
    public Mock<IRoleGrants> Grants { get; } = new();

    public Mock<IDataSetConfigurationProvider> DataSets { get; } = new();

    public Mock<IConnectionConfigurationProvider> Connections { get; } = new();

    public Mock<IDataStoreProvider> DataStores { get; } = new();

    public Mock<IUnrecordedContainerJudgment> Judgment { get; } = new();

    /// <summary>Gets the nesting check the start asks for each data set it judges (FDW-8269); these scenarios judge no data set.</summary>
    public Mock<IDataSetNestingCheck> Nesting { get; } = new();

    /// <summary>Gets the owners' judgment of the containers a run writes (FDW-8482): it admits them in these scenarios.</summary>
    public Mock<IDataStoreRunWrites> RunWrites { get; } = RunWritesThatAdmit();

    public TablesAPipelineCreatesScenario()
    {
        // PipelineRunAuthority's record-only reads answer from the by-id/by-name setup the steps hold (FDW-10803).
        Connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int level, ConfigurationReadOptions options, CancellationToken ct) => Connections.Object.Get(id, ct));
        DataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => DataSets.Object.Get(name, ct));
    }

    private static Mock<IDataStoreRunWrites> RunWritesThatAdmit()
    {
        var writes = new Mock<IDataStoreRunWrites>();
        writes.Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        return writes;
    }

    /// <summary>Gets whether every read the start made of a container ran outside a running pipeline's held tables.</summary>
    public List<bool> ReadsOutsideARun { get; } = [];

    public IGenericResult? Answer { get; set; }
}
