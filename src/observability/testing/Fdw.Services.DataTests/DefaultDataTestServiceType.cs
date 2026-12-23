using System;
using System.Globalization;
using Fdw.Services.DataTests.Logging;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Testing.DataTests;
using Fdw.Services.DataTests.Runs;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Operations.Execution;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataTests;

/// <summary>Registers data test suite configuration in a host (FDW-9687).</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(DataTestServiceTypes), "Default")]
public sealed class DefaultDataTestServiceType : DataTestServiceTypeBase
{
    private const string MaxRunsAtOnceKey = "Testing:DataTestRuns:MaxRunsAtOnce";

    /// <summary>Initializes a new instance of the <see cref="DefaultDataTestServiceType"/> class.</summary>
    public DefaultDataTestServiceType()
        : base("Default", "DataTests:Default", "Default Data Test Services", "Data test suites kept as configuration")
    {
        // Built at start, so a refused attach stops the host (FDW-8314).
        AttachesAtStart<DataTestSuiteConfigurationProvider>();
        Configuration(builder =>
        {
            builder.Services.Configure<List<DataTestSuiteImplementationConfiguration>>(builder.Configuration.GetSection("Testing:DataTestSuite"));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
        Registration((builder, loggerFactory) =>
        {
            var places = DataTestServiceTypes.MaxRunsAtOnce;
            var stated = builder.Configuration[MaxRunsAtOnceKey];
            if ((stated is not null && !int.TryParse(stated, NumberStyles.Integer, CultureInfo.InvariantCulture, out places)) || places <= 0)
            {
                return GenericResult<IHostApplicationBuilder>.Failure(DataTestRunsLog.RunsAtOnceNotACount(
                    (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultDataTestServiceType>(), MaxRunsAtOnceKey, stated ?? string.Empty));
            }

            builder.Services.AddSingleton<IDataTestSuiteImplementationConfigurationProvider, DataTestSuiteImplementationConfigurationProvider>(sp =>
                new DataTestSuiteImplementationConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataTestSuiteImplementationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), DataTestServiceTypes.ConfigurationConnection, "testing", "DataTestSuiteConfiguration"));
            builder.Services.TryAddSingleton<DataTestSuiteConfigurationProvider>(sp =>
            {
                var domain = new DataTestSuiteConfigurationProvider(
                    sp.GetRequiredService<ILogger<DataTestSuiteConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), DataTestServiceTypes.ConfigurationConnection, "testing", "DataTestSuite");
                domain.Register(DataTestSuiteConfigurationProvider.SuiteName, sp.GetRequiredService<IDataTestSuiteImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IDataTestSuiteConfigurationProvider>(sp => sp.GetRequiredService<DataTestSuiteConfigurationProvider>());

            // Running a suite: the run record is the host's execution tracker, and cancel reaches the run through the one run control.
            builder.Services.TryAddSingleton(TimeProvider.System);
            builder.Services.TryAddSingleton<DataTestRunControl>();
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IExecutionRunHolder, DataTestRunControl>(
                sp => sp.GetRequiredService<DataTestRunControl>()));
            builder.Services.TryAddSingleton<IExecutionRunControl, ExecutionRunControl>();
            builder.Services.TryAddSingleton(sp => new DataTestRunHost(
                sp.GetRequiredService<IServiceScopeFactory>(), places, sp.GetRequiredService<ILogger<DataTestRunHost>>()));
            builder.Services.AddHostedService(sp => sp.GetRequiredService<DataTestRunHost>());
            builder.Services.TryAddScoped(sp => new DataTestRuns(
                sp.GetRequiredService<IDataTestSuiteConfigurationProvider>(),
                sp.GetRequiredService<IExecutionTracker>(),
                sp.GetRequiredService<DataTestRunControl>(),
                sp.GetRequiredService<DataTestRunHost>(),
                new DataTestRunContext(
                    sp.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.Main), sp.GetRequiredService<IDataSetConfigurationProvider>(),
                    sp.GetRequiredService<IConnectionConfigurationProvider>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<DataTestRunContext>>()),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetRequiredService<ILogger<DataTestRuns>>()));
            builder.Services.TryAddScoped<IDataTestRuns>(sp => sp.GetRequiredService<DataTestRuns>());
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
    }
}
