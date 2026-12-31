using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Abstractions.Tests;

/// <summary>
/// Tests for ServiceTypeBase configuration registration
/// </summary>
public class ServiceTypeBaseConfigurationTests
{
    [ExcludeFromCodeCoverage]
    private class SimpleCommand : IGenericCommand
    {
        public Guid CommandId { get; } = Guid.NewGuid();
        public DateTime CreatedAt { get; } = DateTime.UtcNow;
        public string CommandType => "Simple";
        public string Category => "Test";
    }

    [ExcludeFromCodeCoverage]
    private class SimpleConfig : IGenericConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "Test";
        // CA1822 is wrong here: the member implements IGenericConfiguration, so it cannot be static.
        [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Implements IGenericConfiguration.")]
        public string ServiceType => "Test";
    }

    [ExcludeFromCodeCoverage]
    private class SimpleService : IGenericService
    {
        public string Id => "test";
        // CA1822 is wrong here: the member implements IGenericConfiguration, so it cannot be static.
        [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Implements IGenericConfiguration.")]
        public string ServiceType => "Test";
        public bool IsAvailable => true;

        public Task<Result<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
            => Task.FromResult(Result<T>.NoValue());

        public Task<Result> Execute(IGenericCommand command, CancellationToken cancellationToken)
            => Task.FromResult(Result.Succeeded());
    }

    [ExcludeFromCodeCoverage]
    private class SimpleFactory : IServiceFactory<SimpleService, SimpleConfig>
    {
        public Result<SimpleService> Create(SimpleConfig configuration)
            => Result<SimpleService>.Succeeded(new SimpleService());

        public Result<SimpleService> Create(IGenericConfiguration configuration)
            => Result<SimpleService>.Succeeded(new SimpleService());

        Result<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
            => Result<IGenericService>.Succeeded(new SimpleService());

        Result<T> IServiceFactory.Create<T>(IGenericConfiguration configuration)
            => Result<T>.Succeeded((T)(IGenericService)new SimpleService());
    }

    [ExcludeFromCodeCoverage]
    private class ConfigurationTestServiceType : ServiceTypeBase<SimpleService, SimpleFactory, SimpleConfig>
    {
        public ConfigurationTestServiceType()
            : base("ConfigTest", "ConfigTestSection", "Config Test Service", "Test",
                   "Test")
        {
        Registration((builder, loggerFactory) =>
        {

                // Inline, because binding from appsettings is three lines in the body that wants
                // it rather than a helper on every service type that does not.
                builder.Services.AddOptions<SimpleConfig>()
                    .BindConfiguration(ConfigurationKey)
                    .ValidateDataAnnotations()
                    .ValidateOnStart();

                return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        }

        // Expose protected method for testing
    }
}
