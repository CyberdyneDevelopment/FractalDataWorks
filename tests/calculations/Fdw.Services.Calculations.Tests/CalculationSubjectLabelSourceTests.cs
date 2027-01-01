using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests;

/// <summary>FDW-11242: a calculation has a label, so a workspace can take it.</summary>
public sealed class CalculationSubjectLabelSourceTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheCalculationIsLabelledByItsName()
    {
        var member = new CalculationEntityDomainConfiguration { Id = Guid.CreateVersion7(), Name = "Orders" };
        var records = new Mock<IDomainRecordProvider<CalculationEntityDomainConfiguration>>();
        records.Setup(r => r.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<CalculationEntityDomainConfiguration>>.Succeeded([member]));
        var source = new CalculationSubjectLabelSource(() => records.Object);

        var labels = await source.Labels([member.Id], TestContext.Current.CancellationToken);

        source.Kind.ShouldBe("Calculation");
        labels.ShouldHaveSucceeded().ShouldNotBeNull()[member.Id].ShouldBe("Orders");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheRegistrationGivesTheWorkspacesTheLabelSource()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        CalculationServiceTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        builder.Services.Any(descriptor => descriptor.ServiceType == typeof(IWorkspaceSubjectLabelSource)).ShouldBeTrue();
    }
}
