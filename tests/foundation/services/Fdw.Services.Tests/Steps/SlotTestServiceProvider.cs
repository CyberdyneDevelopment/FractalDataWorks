using Fdw.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A stand-in domain provider for SlotValuesWhereUsed.feature, which fills placeholders with what it is given, or none.</summary>
internal sealed class SlotTestServiceProvider
    : DomainServiceProviderBase<IGenericService, SlotTestConfiguration, IServiceFactory<IGenericService>, IDomainConfigurationProvider<SlotTestConfiguration>>
{
    public SlotTestServiceProvider(ISlotValues? slotValues)
        : base(NullLogger<DomainServiceProviderBase<IGenericService, SlotTestConfiguration, IServiceFactory<IGenericService>, IDomainConfigurationProvider<SlotTestConfiguration>>>.Instance)
        => SlotValues = slotValues;

    protected override ISlotValues? SlotValues { get; }

    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.Whole;
}
