using System;
using Xunit;
using Shouldly;
using Fdw.Services.Resiliency.Abstractions;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// Unit tests for ResiliencyPolicies TypeCollection lookups.
/// </summary>
[Collection(nameof(ResiliencyTestCollection))]
public sealed class ResiliencyPoliciesTests
{

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void SimplePolicyHasMinimalConfiguration()
    {
        // Act
        var policy = ResiliencyPolicies.ByName("Simple");

        // Assert
        policy.MaxRetries.ShouldBeLessThanOrEqualTo(3);
        policy.InitialDelay.TotalMilliseconds.ShouldBeLessThan(200);
    }
}
