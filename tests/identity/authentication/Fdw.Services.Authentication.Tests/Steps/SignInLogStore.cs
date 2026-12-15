using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.SignIns;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// The AuthDb of SignInLog.feature (FDW-2729, FDW-9639): a configuration gateway double that keeps each call, whether it was made as the system and whether
/// it used the result cache, keeps the rows a write inserts, and answers the reads with what a scenario states or, when it states nothing, with the rows written.
/// </summary>
internal sealed class SignInLogStore : ILogger<DatabaseSignInLog>
{
    /// <summary>Gets the accessor the log runs as the system through.</summary>
    public AuthenticationContextAccessor Accessor { get; } = new();

    /// <summary>Gets or sets who is calling, as the request in hand says.</summary>
    public SignInCaller Caller { get; set; } = SignInCaller.NotKnown;

    /// <summary>Gets or sets what a write of a sign-in answers.</summary>
    public IGenericResult<int> Written { get; set; } = GenericResult<int>.Success(1);

    /// <summary>Gets or sets what a read of the last sign-ins answers.</summary>
    public IGenericResult<IEnumerable<UserLastSignInEntity>> LastRead { get; set; } = GenericResult<IEnumerable<UserLastSignInEntity>>.Success([]);

    /// <summary>Gets or sets what a read of a person's sign-ins answers; none answers with the rows written.</summary>
    public IGenericResult<IEnumerable<UserSignInEntity>>? Listed { get; set; }

    /// <summary>Gets each call, in order.</summary>
    public List<(IDataCommand Command, DataStoreTarget Target)> Calls { get; } = [];

    /// <summary>Gets, for each call, whether it was made as the system.</summary>
    public List<bool> SystemWhenCalled { get; } = [];

    /// <summary>Gets, for each read, whether it used the result cache.</summary>
    public List<bool> CacheUsed { get; } = [];

    /// <summary>Gets the rows the writes inserted.</summary>
    public List<UserSignInEntity> Rows { get; } = [];

    /// <summary>Gets the numbers of the messages the log logged.</summary>
    public List<int> Logged { get; } = [];

    /// <summary>Gets the gateways the log reaches AuthDb through.</summary>
    /// <returns>The gateways.</returns>
    public IConfigurationGatewayProvider Gateways()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) =>
            {
                Called(command, target);
                if (Written.IsSuccess && command is InsertCommand<UserSignInEntity> insert)
                {
                    lock (Rows)
                    {
                        Rows.AddRange(insert.Data);
                    }
                }

                return Task.FromResult(Written);
            });
        gateway
            .Setup(g => g.Execute<IEnumerable<UserLastSignInEntity>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken _) =>
            {
                Called(command, target);
                CacheUsed.Add(useCache);
                return Task.FromResult(LastRead);
            });
        gateway
            .Setup(g => g.Execute<IEnumerable<UserSignInEntity>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken _) =>
            {
                Called(command, target);
                CacheUsed.Add(useCache);
                return Task.FromResult(Listed ?? GenericResult<IEnumerable<UserSignInEntity>>.Success([.. Rows]));
            });
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return gateways.Object;
    }

    /// <summary>Gets who is calling, as the request in hand says it.</summary>
    /// <returns>The caller.</returns>
    public ISignInCaller Callers()
    {
        var callers = new Mock<ISignInCaller>();
        callers.Setup(c => c.Current()).Returns(() => Caller);
        return callers.Object;
    }

    /// <summary>Gets the log over this store.</summary>
    /// <returns>The log.</returns>
    public DatabaseSignInLog Log() => new(Gateways(), Accessor, Callers(), this);

    /// <summary>Gets the one row written.</summary>
    /// <returns>The row.</returns>
    public UserSignInEntity Row() => Xunit.Assert.Single(Xunit.Assert.IsType<InsertCommand<UserSignInEntity>>(Xunit.Assert.Single(Calls).Command).Data);

    /// <summary>Gets the conditions of a filter, flattened.</summary>
    /// <param name="node">The filter's root.</param>
    /// <returns>Its conditions.</returns>
    public static IEnumerable<FilterCondition> Conditions(IFilterNode? node) => node switch
    {
        FilterCondition condition => [condition],
        FilterGroup group => group.Nodes.SelectMany(Conditions),
        _ => [],
    };

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Logged)
        {
            Logged.Add(eventId.Id);
        }
    }

    private void Called(IDataCommand command, DataStoreTarget target)
    {
        lock (Calls)
        {
            SystemWhenCalled.Add(Accessor.Current?.IsSystemContext == true);
            Calls.Add((command, target));
        }
    }
}
