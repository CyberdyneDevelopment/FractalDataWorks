using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// Base class for tenant type options.
/// Tenants can be defined statically or loaded from configuration at runtime.
/// </summary>
public abstract class TenantTypeBase : TypeOptionBase<Guid, TenantTypeBase>, ITenant
{
    /// <summary>
    /// Initializes a new instance with explicit values.
    /// </summary>
    protected TenantTypeBase(
        Guid id,
        string name,
        string slug,
        ITenantTheme theme,
        bool isSelectable,
        string implementation,
        bool isPermanent,
        string? orgPrefix = null,
        string? connectionName = null,
        ITenantOptions? options = null,
        IEnumerable<string>? availableRoles = null,
        bool isGlobal = false)
        : base(id, name)
    {
        Slug = slug;
        OrgPrefix = orgPrefix;
        IsActive = true;
        IsGlobal = isGlobal;
        IsSelectable = isSelectable;
        Implementation = implementation;
        IsPermanent = isPermanent;
        DisplayName = name;
        ConnectionName = connectionName;
        Theme = theme;
        Options = options ?? throw new ArgumentNullException(nameof(options));
        AvailableRoles = availableRoles ?? throw new ArgumentNullException(nameof(availableRoles));
    }

    /// <inheritdoc />
    [TypeLookup("BySlug")]
    public string Slug { get; }

    /// <inheritdoc />
    public string? OrgPrefix { get; }

    /// <inheritdoc />
    public bool IsActive { get; protected set; }

    /// <inheritdoc />
    public bool IsGlobal { get; }

    /// <inheritdoc />
    public bool IsSelectable { get; }

    /// <inheritdoc/>
    public string Implementation { get; }

    /// <inheritdoc/>
    public bool IsPermanent { get; }

    /// <inheritdoc />
    public new string DisplayName { get; }

    /// <inheritdoc />
    public ITenantTheme Theme { get; }

    /// <inheritdoc />
    public ITenantOptions Options { get; }

    /// <inheritdoc />
    public IEnumerable<string> AvailableRoles { get; }

    /// <inheritdoc />
    public string? ConnectionName { get; }

}
