using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>Base of the app types: the options of <see cref="AppTypes"/> (FDW-9993).</summary>
/// <remarks>
/// A type states which services an app of it can be made of. It makes no service of its own and adds no field: every app keeps its row in <c>app.AppConfiguration</c>, whatever
/// its type, and the collection attaches the one provider of that table under the name of each type.
/// </remarks>
public abstract class AppTypeBase
    : ServiceTypeBase<IGenericService, IServiceFactory<IGenericService, IServiceConfiguration>, IServiceConfiguration>,
      IAppType
{
    /// <summary>Initializes a new instance of the <see cref="AppTypeBase"/> class.</summary>
    /// <param name="name">The type's name: the <c>Implementation</c> of the row of an app of this type.</param>
    /// <param name="displayName">The name a person sees.</param>
    /// <param name="description">What an app of this type is for.</param>
    /// <param name="offeredServices">The services an app of this type can be made of, by their names in <see cref="AppServices"/>.</param>
    protected AppTypeBase(string name, string displayName, string description, IReadOnlyList<string> offeredServices)
        : base(name,
               "AppTypes",
               displayName,
               description,
               category: "App",
               defaultDataStoreName: () => PlatformConnection.Name,
               defaultPathName: "app",
               defaultContainerName: "AppConfiguration")
    {
        OfferedServices = offeredServices;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> OfferedServices { get; }

    /// <inheritdoc />
    public bool Offers(string serviceName) => OfferedServices.Contains(serviceName, StringComparer.Ordinal);
}
