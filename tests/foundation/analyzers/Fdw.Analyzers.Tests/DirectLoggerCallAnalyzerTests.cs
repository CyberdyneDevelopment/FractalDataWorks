using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>FDW003: a line is written by a method of a Log class, and a logger may pass on a line it was given.</summary>
public sealed class DirectLoggerCallAnalyzerTests : ResultCodeAnalyzerTestBase<DirectLoggerCallAnalyzer>
{
    private const string Usings = """
        using System;
        using Microsoft.Extensions.Logging;

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AClassThatWritesItsOwnLineReports() => Verify(Usings + """
        public sealed class Store(ILogger logger)
        {
            public void Read() => {|FDW003:logger.Log(LogLevel.Warning, default, "a", null, (state, _) => state)|};
        }
        """, "FDW003");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ALoggerThatPassesALineOnIsSilentAndOneThatMakesALineReports() => Verify(Usings + """
        public sealed class Passing<T>(ILogger inner) : ILogger<T>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

            public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                inner.Log(logLevel, eventId, state, exception, formatter);
            }

            public void Read() => {|FDW003:inner.Log(LogLevel.Warning, default, "a", null, (state, _) => state)|};
        }
        """, "FDW003");

    [Theory]
    [InlineData("LogTrace")]
    [InlineData("LogDebug")]
    [InlineData("LogInformation")]
    [InlineData("LogWarning")]
    [InlineData("LogError")]
    [InlineData("LogCritical")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnExtensionMethodOfALoggerReportsInEveryShapeOfTheCall(string method) => Verify(Usings + $$"""
        public sealed class Store(ILogger<Store> logger, ILogger? optional)
        {
            public void Read(Exception problem)
            {
                {|FDW003:logger.{{method}}("a")|};
                {|FDW003:logger.{{method}}(problem, "a {Key}", 1)|};
                optional?{|FDW003:.{{method}}("a")|};
                {|FDW003:LoggerExtensions.{{method}}(logger, "a")|};
            }
        }
        """, "FDW003");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ALogClassAndAMethodOfTheSameNameOnAnotherTypeAreSilent() => Verify(Usings + """
        public static class StoreLog<T>
        {
            public static void Opened(ILogger<T> logger) => logger.LogInformation("opened");
        }

        public sealed class BuildOutput
        {
            public void LogWarning(string text) => Text = text;

            public string Text { get; private set; } = string.Empty;
        }

        public static class BuildOutputExtensions
        {
            public static void LogError(this BuildOutput output, string text) => output.LogWarning(text);
        }

        public sealed class Store(ILogger<Store> logger, BuildOutput output)
        {
            public void Read()
            {
                StoreLog<Store>.Opened(logger);
                output.LogWarning("a");
                output.LogError("a");
            }
        }
        """, "FDW003");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ALoggerThatMakesALineWithAnExtensionMethodReports() => Verify(Usings + """
        public sealed class Passing(ILogger inner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

            public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                {|FDW003:inner.LogWarning("a")|};
        }
        """, "FDW003");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task TheLogOfAResultCodeIsSilentAndItsOtherMethodsReport() => Verify(Usings + """
        public interface IResultCode
        {
            void Log(ILogger logger);
        }

        public sealed class Refused : IResultCode
        {
            public void Log(ILogger logger) => logger.Log(LogLevel.Error, new EventId(21001, "ORDERS-21001"), "refused");

            public void Read(ILogger logger) => {|FDW003:logger.Log(LogLevel.Error, "a")|};
        }
        """, "FDW003");
}
