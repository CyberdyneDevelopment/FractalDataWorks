using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Configuration;

/// <summary>The implementation provider of members whose record carries a slug (FDW-9992).</summary>
internal sealed class SluggedImplementationProvider(IConfigurationGatewayProvider gateways)
    : ImplementationProviderBase<TestSluggedConfig, ITestDualConfigImplementationConfiguration>(
        NullLogger<ImplementationProviderBase<TestSluggedConfig, ITestDualConfigImplementationConfiguration>>.Instance,
        gateways,
        "PlatformConfiguration",
        "pipe",
        "TestSluggedConfig");
