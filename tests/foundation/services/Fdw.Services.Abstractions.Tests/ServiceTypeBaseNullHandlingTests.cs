using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Messages;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Abstractions.Tests;

/// <summary>
/// Tests for ServiceTypeBase null handling and edge cases
/// </summary>
public class ServiceTypeBaseNullHandlingTests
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
    }

    [ExcludeFromCodeCoverage]
    private class SimpleService : IGenericService
    {
        public string Id => "test";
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
    private class TestProvider : IDomainServiceProvider
    {
        public Task<Result<T>> Get<T>(string name, CancellationToken cancellationToken = default) where T : IGenericService
            => Task.FromResult<Result<T>>(Failure.From(new GenericMessage("Not implemented")));

        public Task<Result<T>> Get<T>(Guid id, CancellationToken cancellationToken = default) where T : IGenericService
            => Task.FromResult<Result<T>>(Failure.From(new GenericMessage("Not implemented")));

        public Task<Result<IReadOnlyList<T>>> Get<T>(CancellationToken cancellationToken = default) where T : IGenericService
            => Task.FromResult<Result<IReadOnlyList<T>>>(Failure.From(new GenericMessage("Not implemented")));
    }

    [ExcludeFromCodeCoverage]
    private class TestServiceType : ServiceTypeBase<SimpleService, SimpleFactory, SimpleConfig>
    {
        public TestServiceType()
            : base("Test", "TestSection", "Test", "Test",
                   "Test")
        {
        Registration((builder, loggerFactory) =>
        {
                return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        }

    }

    

}
