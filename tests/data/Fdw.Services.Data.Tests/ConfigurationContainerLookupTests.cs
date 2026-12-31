using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>FDW-10708: a declared connection whose gateway cannot be had fails the lookup, and never makes a smaller list.</summary>
public sealed class ConfigurationContainerLookupTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void AGatewayThatCannotBeHadFailsEveryRead()
    {
        var lookup = new ConfigurationContainerLookup(
            () => Failure.From(new GenericMessage("no gateway")), NullLogger<ConfigurationContainerLookup>.Instance);

        var one = lookup.Get("Connection");
        var all = lookup.All();
        var ofCategory = lookup.ByCategory("conn");

        one.IsFailure.ShouldBeTrue();
        one.Messages.Select(message => message.Message).ShouldContain("no gateway");
        all.IsFailure.ShouldBeTrue();
        all.Messages.Select(message => message.Message).ShouldContain("no gateway");
        ofCategory.IsFailure.ShouldBeTrue();
        ofCategory.Messages.Select(message => message.Message).ShouldContain("no gateway");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void TheContainersOfEveryStoreAreListed()
    {
        var container = Mock.Of<IDataContainer>(c => c.Name == "Connection");
        var path = Mock.Of<IDataNodePath>(p => p.Name == "conn" && p.Containers == new[] { container });
        var store = Mock.Of<IDataStore>(s => s.Name == "PlatformConfiguration" && s.Paths == new[] { path });
        var lookup = new ConfigurationContainerLookup(
            () => Result<IReadOnlyList<IDataStore>>.Succeeded([store]), NullLogger<ConfigurationContainerLookup>.Instance);

        lookup.All().ShouldHaveSucceeded().ShouldHaveSingleItem().ShouldBe(container);
        lookup.Get("Connection").ShouldHaveSucceeded().ShouldBe(container);
        lookup.ByCategory("other").ShouldHaveSucceeded().ShouldBeEmpty();
    }
}
