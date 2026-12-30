using System.Linq;
using Shouldly;
using Xunit;
using ExecutionStrategiesCollection = Fdw.Commands.Data.Abstractions.ExecutionStrategies;

namespace Fdw.Commands.Data.Abstractions.Tests.ExecutionStrategies;

/// <summary>
/// Tests for ExecutionStrategy TypeCollection and concrete strategies.
/// </summary>
public sealed class ExecutionStrategyTests
{

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void StaticPropertiesProvideDirectAccess()
    {
        // Assert - All strategies are accessible via static properties
        ExecutionStrategiesCollection.Sequential.ShouldNotBeNull();
        ExecutionStrategiesCollection.Sequential.Name.ShouldBe("Sequential");

        ExecutionStrategiesCollection.Parallel.ShouldNotBeNull();
        ExecutionStrategiesCollection.Parallel.Name.ShouldBe("Parallel");

        ExecutionStrategiesCollection.SequentialStopOnFailure.ShouldNotBeNull();
        ExecutionStrategiesCollection.SequentialStopOnFailure.Name.ShouldBe("SequentialStopOnFailure");

        ExecutionStrategiesCollection.SequentialContinueOnFailure.ShouldNotBeNull();
        ExecutionStrategiesCollection.SequentialContinueOnFailure.Name.ShouldBe("SequentialContinueOnFailure");
    }
}
