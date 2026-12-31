using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Tests.PrivilegedColumns;

/// <summary>
/// FDW-8718, clause 4: a refused privileged read writes its line, at its level, and a read that is admitted or asks for nothing writes none. The refusals' codes and
/// statuses are the scenarios of PrivilegedColumns.feature; this is the line each writes.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "DataGateway")]
public class PrivilegedReadsLoggingTests
{
    private const string Container = "Orders";
    private const string Permission = "tenants:read";

    private sealed class Recorded : ILogger
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, formatter(state, exception)));
    }

    private static IQueryCommand Query(bool includePrivileged)
    {
        var query = new Mock<IQueryCommand>();
        query.SetupGet(q => q.ReturnedDatumTypes).Returns(includePrivileged ? Fdw.Schema.DatumTypes.DefaultsAnd(Fdw.Schema.DatumTypes.Privileged) : []);
        return query.Object;
    }

    private static IAuthenticationContext Caller(bool isSystem, params string[] permissions)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns("user-7");
        caller.SetupGet(c => c.IsSystemContext).Returns(isSystem);
        caller.SetupGet(c => c.Permissions).Returns(permissions);
        return caller.Object;
    }

    private static IDataContainer Orders()
    {
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(Container);
        return container.Object;
    }

    [Fact]
    public void ARefusedReadWithNoCallerWritesItsLineAsAWarning()
    {
        var log = new Recorded();

        var refusal = PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(null, null, Permission), log.ForOwner<PrivilegedReadsLoggingTests>());

        refusal.ShouldNotBeNull();
        var line = log.Lines.ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Warning);
        line.Text.ShouldContain(Container);
        line.Text.ShouldContain("no caller is established");
    }

    [Fact]
    public void ARefusedReadByACallerWhoDoesNotHoldThePermissionWritesItsLineAsAWarningNamingThePermission()
    {
        var log = new Recorded();

        var refusal = PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(Caller(false, "orders:read"), null, Permission), log.ForOwner<PrivilegedReadsLoggingTests>());

        refusal.ShouldNotBeNull();
        var line = log.Lines.ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Warning);
        line.Text.ShouldContain("user-7");
        line.Text.ShouldContain(Container);
        line.Text.ShouldContain(Permission);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ARefusedReadWhenNoPermissionIsConfiguredWritesItsLineAsAnError(string? configured)
    {
        var log = new Recorded();

        var refusal = PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(Caller(false, Permission), null, configured), log.ForOwner<PrivilegedReadsLoggingTests>());

        refusal.ShouldNotBeNull();
        var line = log.Lines.ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Error);
        line.Text.ShouldContain(Container);
        line.Text.ShouldContain("PrivilegedReadPermission is not configured");
    }

    [Fact]
    public void AReadThatIsAdmittedOrAsksForNothingWritesNoLine()
    {
        var log = new Recorded();

        PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(Caller(false, Permission), null, Permission), log.ForOwner<PrivilegedReadsLoggingTests>()).ShouldBeNull();
        PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(Caller(false, "tenants:*"), null, Permission), log.ForOwner<PrivilegedReadsLoggingTests>()).ShouldBeNull();
        PrivilegedReads.Refusal(Query(true), Orders(), new ContainerReader(Caller(true), null, null), log.ForOwner<PrivilegedReadsLoggingTests>()).ShouldBeNull();
        PrivilegedReads.Refusal(Query(false), Orders(), new ContainerReader(null, null, null), log.ForOwner<PrivilegedReadsLoggingTests>()).ShouldBeNull();

        log.Lines.ShouldBeEmpty(string.Join("; ", log.Lines.Select(line => line.Text)));
    }
}
