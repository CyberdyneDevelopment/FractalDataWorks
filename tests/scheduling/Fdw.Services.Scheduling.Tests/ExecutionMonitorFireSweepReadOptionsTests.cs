using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>
/// FDW-10803: <see cref="ExecutionMonitorFireSweep"/> reads each watched schedule record-only -- it judges the fires, never a
/// member another domain fills -- so the sweep needs no DescriptionLanguage setting, which a scheduler host must not depend on.
/// Before, it read each schedule whole.
/// </summary>
public sealed class ExecutionMonitorFireSweepReadOptionsTests
{
    [Fact]
    public async Task AWatchedScheduleIsReadWithoutFilledMembers()
    {
        var subject = new WatchedSubject(Guid.CreateVersion7(), Guid.CreateVersion7());

        var subjects = new Mock<IExecutionMonitorSubjects>();
        subjects
            .Setup(s => s.Of(It.IsAny<IEvaluationSubjectKind>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<WatchedSubject>>.Success([subject]));

        var schedules = new Mock<IScheduleConfigurationProvider>();
        // The read's answer does not matter to this test; a failure makes the sweep judge the schedule no further, so no
        // execution tracker or evaluation is needed. Both overloads answer, so the sweep runs whichever one it calls; only
        // the Verify tells the record-only read (the new 4-argument overload) from a filling one (the 2-argument).
        schedules
            .Setup(s => s.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IScheduleImplementationConfiguration>.Failure(new GenericMessage("the schedule row could not be read")));
        schedules
            .Setup(s => s.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IScheduleImplementationConfiguration>.Failure(new GenericMessage("the schedule row could not be read")));

        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationContextAccessor>(new AuthenticationContextAccessor());
        services.AddSingleton(subjects.Object);
        services.AddSingleton(schedules.Object);
        await using var provider = services.BuildServiceProvider();

        var sweep = new ExecutionMonitorFireSweep(
            new AuthenticationContextAccessor(),
            new Mock<ISlotRole>().Object,
            new ExecutionMonitorSettings(3600),
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<ExecutionMonitorFireSweep>.Instance);

        // Evaluate is the one pass the background loop runs; it is protected, so one pass is driven directly here.
        var evaluate = typeof(ExecutionMonitorFireSweep).GetMethod("Evaluate", BindingFlags.Instance | BindingFlags.NonPublic).ShouldNotBeNull();
        var pass = (Task<IGenericResult>)evaluate.Invoke(sweep, [TestContext.Current.CancellationToken]).ShouldNotBeNull();
        var result = await pass;

        result.IsSuccess.ShouldBeTrue();
        schedules.Verify(
            s => s.Get(
                It.IsAny<Guid>(),
                It.IsAny<int>(),
                It.Is<ConfigurationReadOptions>(o => !o.FillsMembers),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
