using System;
using FluentValidation.TestHelper;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Validation;
using Xunit;

namespace Fdw.Services.Settings.Tests;

public sealed class RoleSettingConfigurationValidatorTests
{
    private readonly RoleSettingConfigurationValidator _validator = new();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void ValidConfigurationPassesValidation()
    {
        // Arrange
        var config = new RoleSettingImplementationConfiguration
        {
            IsActive = true,
            TenantId = Guid.NewGuid(),
            RoleName = "Admin",
            SettingName = "MaxRows",
            SettingValue = "500"
        };

        // Act
        var result = _validator.TestValidate(config);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void EmptyTenantIdFailsValidation()
    {
        // Arrange
        var config = new RoleSettingImplementationConfiguration
        {
            IsActive = true,
            TenantId = Guid.Empty,
            RoleName = "Admin",
            SettingName = "MaxRows",
            SettingValue = "500"
        };

        // Act
        var result = _validator.TestValidate(config);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.TenantId);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void EmptyRoleNameFailsValidation()
    {
        // Arrange
        var config = new RoleSettingImplementationConfiguration
        {
            IsActive = true,
            TenantId = Guid.NewGuid(),
            RoleName = string.Empty,
            SettingName = "MaxRows",
            SettingValue = "500"
        };

        // Act
        var result = _validator.TestValidate(config);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.RoleName);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void EmptySettingNameFailsValidation()
    {
        // Arrange
        var config = new RoleSettingImplementationConfiguration
        {
            IsActive = true,
            TenantId = Guid.NewGuid(),
            RoleName = "Admin",
            SettingName = string.Empty,
            SettingValue = "500"
        };

        // Act
        var result = _validator.TestValidate(config);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.SettingName);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void EmptySettingValueFailsValidation()
    {
        // Arrange
        var config = new RoleSettingImplementationConfiguration
        {
            IsActive = true,
            TenantId = Guid.NewGuid(),
            RoleName = "Admin",
            SettingName = "MaxRows",
            SettingValue = string.Empty
        };

        // Act
        var result = _validator.TestValidate(config);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.SettingValue);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData("MaxRows")]
    [InlineData("Documents.PreviewMaxRows")]
    [InlineData("Model.X.ContextTokens")]
    [InlineData("Model.gpt-4o.Context_Tokens")]
    public void ADottedSettingNamePassesValidation(string name)
        => _validator.TestValidate(Row(name)).ShouldNotHaveValidationErrorFor(x => x.SettingName);

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData(".Documents")]
    [InlineData("Documents.")]
    [InlineData("Documents..PreviewMaxRows")]
    [InlineData("1Documents.PreviewMaxRows")]
    [InlineData("Documents.Preview Max")]
    [InlineData("Documents/PreviewMaxRows")]
    public void ASettingNameOutsideTheRuleFailsValidation(string name)
        => _validator.TestValidate(Row(name)).ShouldHaveValidationErrorFor(x => x.SettingName);

    private static RoleSettingImplementationConfiguration Row(string name)
        => new() { IsActive = true, TenantId = Guid.NewGuid(), RoleName = "Admin", SettingName = name, SettingValue = "1" };
}
