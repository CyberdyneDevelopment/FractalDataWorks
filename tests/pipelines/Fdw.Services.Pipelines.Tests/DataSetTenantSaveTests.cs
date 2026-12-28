using System;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-10939: the saves of a data set under a name another tenant has.</summary>
public sealed class DataSetTenantSaveTests() : TenantSaveTestsBase<IDataSetImplementationConfiguration, DataSetDomainConfiguration>("DataSet")
{
    private protected override DomainConfigurationProviderBase<IDataSetImplementationConfiguration, DataSetDomainConfiguration> Provider(TenantRows<DataSetDomainConfiguration> rows)
    {
        var placement = new Mock<IConfigurationPlacement>();
        placement.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        writer.SetReturnsDefault(Task.FromResult<IGenericResult<string>>(GenericResult<string>.Success("en-US")));
        return new DataSetConfigurationProvider(
            NullLogger<DataSetConfigurationProvider>.Instance, rows.Gateways, TenantRows<DataSetDomainConfiguration>.Store, TenantRows<DataSetDomainConfiguration>.Schema,
            "DataSet", placement.Object, writer.Object, Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>(), Mock.Of<ITransformationAttachmentProvider>(),
            new Lazy<IDataStoreConfigurationProvider>(() => Mock.Of<IDataStoreConfigurationProvider>()), new UnavailableAppLinks());
    }

    private protected override IDataSetImplementationConfiguration Record() => new SimpleDataSetConfiguration();
}
