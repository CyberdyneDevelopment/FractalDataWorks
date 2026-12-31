using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Data.Tests;

/// <summary>A configuration store that holds one data set, or none, for the read a save makes of the stored record (FDW-11068).</summary>
internal static class HeldDataSet
{
    /// <summary>The gateways onto a store.</summary>
    /// <param name="stored">The data set the store holds; null for an empty store.</param>
    /// <returns>The gateway provider.</returns>
    public static IConfigurationGatewayProvider Gateways(IDataSetImplementationConfiguration? stored = null)
        => Gateways(Result<IEnumerable<DataSetDomainConfiguration>>.Succeeded(stored is null
            ? []
            : [new DataSetDomainConfiguration { Id = stored.Id, Name = stored.Name, Domain = "DataSet", Implementation = SimpleDataSetConfiguration.ImplementationName }]));

    /// <summary>The gateways onto a store that answers the read of the domain row with this.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The gateway provider.</returns>
    public static IConfigurationGatewayProvider Gateways(Result<IEnumerable<DataSetDomainConfiguration>> answer)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<DataSetDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return gateways.Object;
    }

    /// <summary>Registers the implementation provider that answers the stored record.</summary>
    /// <param name="provider">The data set provider.</param>
    /// <param name="stored">The data set the store holds.</param>
    public static void Register(DataSetConfigurationProvider provider, IDataSetImplementationConfiguration stored)
    {
        var implementation = new Mock<IImplementationConfigurationProvider<IDataSetImplementationConfiguration>>();
        implementation
            .Setup(p => p.Get(stored.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(stored));
        provider.Register(SimpleDataSetConfiguration.ImplementationName, implementation.Object).IsSuccess.ShouldBeTrue();
    }
}
