using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fdw.MessageLogging;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Rights;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Content;

/// <summary>Every refusal of a changed or turned-off pipeline, and of another person's rights, has a client message.</summary>
public class RefusalClientMessageTests
{
    public static TheoryData<Type> RefusalLogs => new()
    {
        typeof(PipelineContentLog<>),
        typeof(RunContentSaveLog<>),
        typeof(RunRightsRemovalLog<>),
        typeof(PipelineAccessLog<>),
        typeof(RunContentGateLog<>),
    };

    [Theory]
    [MemberData(nameof(RefusalLogs))]
    public void Every_warning_or_error_of_a_refusal_log_has_a_client_message(Type log)
    {
        Without(Messages(log)).ShouldBeEmpty();
    }

    // Why one event: the other messages of PipelineRunsLog are older than these refusals.
    [Fact]
    public void The_refusal_of_a_turned_off_pipeline_has_a_client_message()
    {
        var turnedOff = Messages(typeof(PipelineRunsLog<>)).Where(entry => entry.Attribute.EventId == 20835).ToList();

        turnedOff.Count.ShouldBe(1);
        Without(turnedOff).ShouldBeEmpty();
    }

    private static IEnumerable<(string Name, MessageLoggingAttribute Attribute)> Messages(Type log) =>
        log.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .SelectMany(method => method.GetCustomAttributes<MessageLoggingAttribute>().Select(attribute => ($"{log.Name}.{method.Name}", attribute)));

    private static List<string> Without(IEnumerable<(string Name, MessageLoggingAttribute Attribute)> messages) =>
        [.. messages
            .Where(entry => entry.Attribute.Level >= LogLevel.Warning && string.IsNullOrWhiteSpace(entry.Attribute.ClientMessage))
            .Select(entry => entry.Name)];
}
