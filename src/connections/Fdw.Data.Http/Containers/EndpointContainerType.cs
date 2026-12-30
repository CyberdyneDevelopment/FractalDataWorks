using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Conventions;
using Fdw.Data.Abstractions;

namespace Fdw.Data.Http.Containers;

/// <summary>
/// Container type for REST API endpoints.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ContainerTypes), "Endpoint")]
public sealed class EndpointContainerType : ContainerTypeBase
{
    /// <summary>Whether an endpoint container that states nothing flattens nested objects. A host can change it at registration.</summary>
    [PlatformDefault]
    public bool DefaultFlattenNestedObjects { get; set; }

    /// <summary>The separator of an endpoint container that states none. A host can change it at registration.</summary>
    [PlatformDefault]
    public string DefaultFlattenSeparator { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="EndpointContainerType"/> class.
    /// </summary>
    public EndpointContainerType()
        : base(
            name: "Endpoint",
            displayName: "REST Endpoint",
            description: "REST API endpoint container with HTTP method support",
            supportsSchemaDiscovery: true,
            supportedOperations: ["Query"])
    {
        DefaultFlattenNestedObjects = false;
        DefaultFlattenSeparator = ".";
    }
}
