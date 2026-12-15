using System;
using System.Collections.Generic;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.EndpointTypeOptions;
using Microsoft.Extensions.Hosting;

namespace Fdw.Web.RestEndpoints.Tests.EndpointTypeOptions;

/// <summary>
/// FDW-9650: an endpoint whose request declares a target the authorization_details check cannot honour (a type that is not an authorization detail
/// type, a class declaration with no property, a property that cannot be read) fails its Register, so the host stops, and is never routed.
/// </summary>
[Trait("Category", "Security")]
public sealed class AuthorizationTargetRegistrationTests
{
    /// <summary>A request declaring a type that is not in AuthorizationDetailTypes.</summary>
    public sealed class UnknownTypeRequest
    {
        [AuthorizationTarget("galaxy")]
        public string GalaxyId { get; set; } = string.Empty;
    }

    /// <summary>A request declaring a tenant.</summary>
    public sealed class TenantRequest
    {
        [AuthorizationTarget("tenant")]
        public Guid TenantId { get; set; }
    }

    /// <summary>A request class declaring a target with no property.</summary>
    [AuthorizationTarget("tenant")]
    public sealed class NoPropertyRequest
    {
        public Guid TenantId { get; set; }
    }

    /// <summary>A request class declaring, on the class, the property that holds its target.</summary>
    [AuthorizationTarget("tenant", Property = nameof(ClassDeclaredRequest.TenantId))]
    public sealed class ClassDeclaredRequest
    {
        public Guid TenantId { get; set; }
    }

    /// <summary>A request declaring a target on a property that cannot be read as targets.</summary>
    public sealed class UnreadableRequest
    {
        [AuthorizationTarget("tenant")]
        public Dictionary<string, string> Tenants { get; set; } = [];
    }

    /// <summary>A request declaring a kind that is not in AuthorizationTargetKinds.</summary>
    public sealed class UnknownKindRequest
    {
        [AuthorizationTarget("tenant", Kind = "galaxy-kind")]
        public string ItemKey { get; set; } = string.Empty;
    }

    /// <summary>A request declaring the shipped "value" kind.</summary>
    public sealed class ValueKindRequest
    {
        [AuthorizationTarget("tenant", Kind = "value")]
        public string TenantId { get; set; } = string.Empty;
    }

    public abstract class UnknownKindEndpoint : FastEndpoints.Endpoint<UnknownKindRequest, object>;

    public abstract class ValueKindEndpoint : FastEndpoints.Endpoint<ValueKindRequest, object>;

    public abstract class UnknownTypeEndpoint : FastEndpoints.Endpoint<UnknownTypeRequest, object>;

    public abstract class TenantEndpoint : FastEndpoints.Endpoint<TenantRequest, object>;

    public abstract class NoPropertyEndpoint : FastEndpoints.Endpoint<NoPropertyRequest, object>;

    public abstract class ClassDeclaredEndpoint : FastEndpoints.Endpoint<ClassDeclaredRequest, object>;

    public abstract class UnreadableEndpoint : FastEndpoints.Endpoint<UnreadableRequest, object>;

    private sealed class TestEndpointOption(Type endpointType)
        : EndpointTypeOptionBase(endpointType.Name, endpointType, $"The {endpointType.Name} endpoint.", "Test");

    [Fact]
    [Trait("Priority", "P0")]
    public void AnUnknownTypeFailsRegistrationAndTheEndpointIsNotRouted()
    {
        var registered = new TestEndpointOption(typeof(UnknownTypeEndpoint)).Register(Host.CreateApplicationBuilder());

        registered.IsFailure.ShouldBeTrue();
        registered.CurrentMessage.ShouldNotBeNull().ShouldContain("galaxy");
        DeclaredEndpoints.IsDeclared(typeof(UnknownTypeEndpoint)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ADeclaredTypeRegisters()
    {
        new TestEndpointOption(typeof(TenantEndpoint)).Register(Host.CreateApplicationBuilder()).IsSuccess.ShouldBeTrue();

        DeclaredEndpoints.IsDeclared(typeof(TenantEndpoint)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AClassDeclarationThatSetsAPropertyRegisters()
    {
        new TestEndpointOption(typeof(ClassDeclaredEndpoint)).Register(Host.CreateApplicationBuilder()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AClassDeclarationWithNoPropertyFailsRegistration()
    {
        new TestEndpointOption(typeof(NoPropertyEndpoint)).Register(Host.CreateApplicationBuilder()).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void APropertyThatCannotBeReadAsTargetsFailsRegistration()
    {
        new TestEndpointOption(typeof(UnreadableEndpoint)).Register(Host.CreateApplicationBuilder()).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AnUnknownKindFailsRegistrationAndTheEndpointIsNotRouted()
    {
        var registered = new TestEndpointOption(typeof(UnknownKindEndpoint)).Register(Host.CreateApplicationBuilder());

        registered.IsFailure.ShouldBeTrue();
        registered.CurrentMessage.ShouldNotBeNull().ShouldContain("galaxy-kind");
        DeclaredEndpoints.IsDeclared(typeof(UnknownKindEndpoint)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ADeclaredKindRegisters()
    {
        new TestEndpointOption(typeof(ValueKindEndpoint)).Register(Host.CreateApplicationBuilder()).IsSuccess.ShouldBeTrue();
    }
}
