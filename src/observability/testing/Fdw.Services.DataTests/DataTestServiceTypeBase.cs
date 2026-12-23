using Fdw.Abstractions;
using Fdw.Conventions;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;

namespace Fdw.Services.DataTests;

/// <summary>The base of the data test service types.</summary>
public abstract class DataTestServiceTypeBase : ServiceTypeBase<IGenericService, IDataTestServiceFactory, IServiceConfiguration>, IDataTestServiceType
{
    /// <summary>The category of these service types.</summary>
    [PlatformDefault]
    public const string DefaultCategory = "DataTests";

    /// <summary>Initializes a new instance of the <see cref="DataTestServiceTypeBase"/> class.</summary>
    /// <param name="name">The service type's name.</param>
    /// <param name="sectionName">Its configuration section.</param>
    /// <param name="displayName">Its display name.</param>
    /// <param name="description">What it provides.</param>
    /// <param name="category">Its category; the data tests category when none is given.</param>
    protected DataTestServiceTypeBase(
        string name, string sectionName, string displayName, string description, string? category = null)
        : base(name, sectionName, displayName, description, category ?? DefaultCategory)
    {
    }
}
