using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Services.Data.Clients.Models;

/// <summary>
/// A data set field as a create or an update states it. On an update, a field the data set already has (matched by name) keeps every value the
/// request does not send; a new field takes what it sends, and the field's own declared value for what it may leave out (FDW-8005).
/// </summary>
public sealed class CreateDataSetFieldRequest
{
    /// <summary>The member <see cref="Clear"/> states to clear <see cref="MaxLength"/>.</summary>
    public const string MaxLengthMember = "maxLength";

    /// <summary>The member <see cref="Clear"/> states to clear <see cref="DefaultValue"/>.</summary>
    public const string DefaultValueMember = "defaultValue";

    /// <summary>The members <see cref="Clear"/> may hold: they have no empty value that could mean "clear".</summary>
    public static IReadOnlyList<string> ClearableMembers { get; } = [MaxLengthMember, DefaultValueMember];

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Gets or sets the description; an empty string clears it.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the <c>ClassificationId</c> of the field's data classification level (see
    /// <c>GET /data-classifications</c>). A new field that leaves it out is <c>NotYetClassified</c>. An id that is not a level is refused.
    /// </summary>
    public int? ClassificationId { get; set; }

    /// <summary>
    /// Gets or sets the <c>DatumTypeId</c> of what the field's data is (see <c>GET /datum-types</c>). A new field that leaves
    /// it out is <c>NotYetTyped</c>. An id that is not a datum type is refused (FDW-988).
    /// </summary>
    public int? DatumTypeId { get; set; }
    /// <summary>
    /// Gets or sets the field's data type: the name of a <c>DataTypes</c> option, such as <c>Int32</c>,
    /// <c>String</c> or <c>DateTimeOffset</c> (see <c>GET /data-types</c>). A new field that leaves it out is not typed yet.
    /// A name that is not an option, a CLR type name such as <c>System.String</c> included, is refused (FDW-1159).
    /// </summary>
    public string? DataType { get; set; }
    /// <summary>Gets or sets whether the field allows null. A new field states it (FDW-3823).</summary>
    public bool? IsNullable { get; set; }

    /// <summary>Gets or sets whether the field is a key.</summary>
    public bool? IsKey { get; set; }
    /// <summary>Gets or sets whether the field is required.</summary>
    public bool? IsRequired { get; set; }
    /// <summary>Gets or sets whether the field is indexed.</summary>
    public bool? IsIndexed { get; set; }
    /// <summary>
    /// Gets or sets whether API callers may filter on the field. A new field states it: there is no default (FDW-1102).
    /// </summary>
    public bool? IsFilterable { get; set; }
    /// <summary>Gets or sets the maximum length; cleared through <see cref="Clear"/>.</summary>
    public int? MaxLength { get; set; }
    /// <summary>Gets or sets the default value, which may be an empty string; cleared through <see cref="Clear"/>.</summary>
    public string? DefaultValue { get; set; }
    /// <summary>Gets or sets whether the field is calculated. A field is calculated by stating <see cref="CalculationName"/>.</summary>
    public bool? IsCalculated { get; set; }
    /// <summary>Gets or sets the name of the configured calculation that computes this field's value; an empty string clears it.</summary>
    public string? CalculationName { get; set; }
    /// <summary>Gets or sets whether this field participates as a join key for cross-source joins.</summary>
    public bool? IsJoinKey { get; set; }
    /// <summary>Gets or sets the property role; an empty string clears it.</summary>
    public string? Role { get; set; }
    /// <summary>Gets or sets the ordinal position.</summary>
    public int? Ordinal { get; set; }
    /// <summary>Gets or sets the members to clear on a field the data set already has: any of <see cref="ClearableMembers"/>.</summary>
    public IList<string>? Clear { get; set; }

    /// <summary>Whether <see cref="Clear"/> states a member.</summary>
    /// <param name="member">One of <see cref="ClearableMembers"/>.</param>
    /// <returns>True when the member is to be cleared.</returns>
    public bool Clears(string member) => Clear is not null && Clear.Contains(member, StringComparer.OrdinalIgnoreCase);

    /// <summary>The clearable members this request also sends a value for.</summary>
    /// <returns>Those members.</returns>
    public IEnumerable<string> SentClearableMembers()
    {
        if (MaxLength is not null) yield return MaxLengthMember;
        if (DefaultValue is not null) yield return DefaultValueMember;
    }
}
