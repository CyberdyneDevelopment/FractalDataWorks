using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Lists an organization's latest reminders.</summary>
public class ListLatestRemindersRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets how many to list.</summary>
    [QueryParam]
    public int Take { get; set; } = 50;
}
