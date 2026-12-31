using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.MessageLogging.Abstractions.Tests;

/// <summary>A logger handed to another class (FDW-9710): it writes to the logger it came from.</summary>
public sealed class LoggerOwnerExtensionsTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ALineIsWrittenToTheLoggerItCameFrom()
    {
        var error = new InvalidOperationException("broken");
        var inner = new Mock<ILogger>();
        inner.Setup(logger => logger.IsEnabled(LogLevel.Warning)).Returns(true);

        var owned = inner.Object.ForOwner<LoggerOwnerExtensionsTests>();
        owned.Log(LogLevel.Warning, new EventId(31000, "Missing"), "state", error, (state, _) => state);

        owned.IsEnabled(LogLevel.Warning).ShouldBeTrue();
        owned.IsEnabled(LogLevel.Debug).ShouldBeFalse();
        inner.Verify(logger => logger.Log(LogLevel.Warning, new EventId(31000, "Missing"), "state", error, It.IsAny<Func<string, Exception?, string>>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AScopeIsOpenedOnTheLoggerItCameFrom()
    {
        var scope = Mock.Of<IDisposable>();
        var inner = new Mock<ILogger>();
        inner.Setup(logger => logger.BeginScope("run")).Returns(scope);

        inner.Object.ForOwner<LoggerOwnerExtensionsTests>().BeginScope("run").ShouldBeSameAs(scope);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ALoggerThatHasTheOwnerIsGivenBackAsItIs()
    {
        ILogger logger = NullLogger<LoggerOwnerExtensionsTests>.Instance;

        logger.ForOwner<LoggerOwnerExtensionsTests>().ShouldBeSameAs(logger);
    }
}
