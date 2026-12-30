using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Pipelines.Webhooks;
using Shouldly;
using Xunit;
using Fdw.Services.Etl.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Webhooks;

/// <summary>Reading the values of a call to a webhook trigger out of its JSON body (FDW-1884).</summary>
public sealed class WebhookBodyMapperTests
{
    private static WebhookTriggerParameterMapConfiguration Map(string path, string parameter) => new() { BodyPath = path, ParameterName = parameter };

    private static List<KeyValuePair<string, string>> Values(string body, params WebhookTriggerParameterMapConfiguration[] maps)
    {
        var read = WebhookBodyMapper.Map(body, maps, NullLogger.Instance);
        read.HasSucceeded(out var readValue).ShouldBeTrue();
        return [.. readValue!];
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AValueAtAPathBecomesTheParameterItIsMappedTo()
    {
        var values = Values("""{ "region": "EU", "order": { "limit": 50, "all": true } }""",
            Map("region", "Region"), Map("order.limit", "Limit"), Map("order.all", "All"));

        values.Select(pair => $"{pair.Key}={pair.Value}").ShouldBe(["Region=EU", "Limit=50", "All=true"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AnArrayIsGivenAsItsJsonTextSoAListParameterCanTakeIt()
    {
        var values = Values("""{ "cols": ["Name", "City"] }""", Map("cols", "Columns"));

        values.ShouldHaveSingleItem().Value.ShouldBe("""["Name", "City"]""");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData("""{ "other": 1 }""")]
    [InlineData("""{ "region": null }""")]
    [InlineData("""{ "region": { } }""")]
    [InlineData("""[1, 2]""")]
    [InlineData("")]
    public void APathThatFindsNothingSuppliesNothing(string body)
    {
        var path = body.Contains("{ }", System.StringComparison.Ordinal) ? "region.deeper" : "region";

        Values(body, Map(path, "Region")).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ABodyThatIsNotJsonIsRefusedWhenAMappingNeedsIt()
    {
        var read = WebhookBodyMapper.Map("{ nope", [Map("region", "Region")], NullLogger.Instance);

        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ABodyThatIsNotJsonIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var read = WebhookBodyMapper.Map("{ nope", [Map("region", "Region")], logger);

        read.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, EtlResultCodes.ByName("InvalidWebhookCall").Code, StringComparison.Ordinal) && entry.Message.Contains("not JSON", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ABodyIsNotReadWhenThereAreNoMappings()
    {
        var read = WebhookBodyMapper.Map("{ nope", [], NullLogger.Instance);

        read.HasSucceeded(out var readValue).ShouldBeTrue();
        readValue.ShouldBeEmpty();
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, EventId Event, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));
    }
}
