using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Messaging;

/// <summary>The part of a <c>msg.MessagingConfiguration</c> row that says where messages are kept (FDW-10819).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class MessagingStoreConfiguration
{
    /// <summary>Gets or sets the name of the data store.</summary>
    public string DataStoreName { get; set; } = string.Empty;

    /// <summary>Gets or sets the tenant that owns the row.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets whether this is the newest version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been deleted.</summary>
    public bool IsDeleted { get; set; }
}
