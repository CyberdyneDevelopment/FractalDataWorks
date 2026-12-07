using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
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
        query.SetupGet(q => q.IncludePrivileged).Returns(includePrivileged);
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

    private static IContainerSchema Schema() => new Mock<IContainerSchema>().Object;

    [Fact]
    public void ARefusedReadWithNoCallerWritesItsLineAsAWarning()
    {
        var log = new Recorded();

        var refusal = PrivilegedReads.Refusal(Query(true), Container, Schema(), null, Permission, log);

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

        var refusal = PrivilegedReads.Refusal(Query(true), Container, Schema(), Caller(false, "orders:read"), Permission, log);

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

        var refusal = PrivilegedReads.Refusal(Query(true), Container, Schema(), Caller(false, Permission), configured, log);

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

        PrivilegedReads.Refusal(Query(true), Container, Schema(), Caller(false, Permission), Permission, log).ShouldBeNull();
        PrivilegedReads.Refusal(Query(true), Container, Schema(), Caller(false, "tenants:*"), Permission, log).ShouldBeNull();
        PrivilegedReads.Refusal(Query(true), Container, Schema(), Caller(true), null, log).ShouldBeNull();
        PrivilegedReads.Refusal(Query(false), Container, Schema(), null, null, log).ShouldBeNull();

        log.Lines.ShouldBeEmpty(string.Join("; ", log.Lines.Select(line => line.Text)));
    }
}
