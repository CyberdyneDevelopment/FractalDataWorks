using System;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Connections.Http.Paging.Styles;

/// <summary>
/// The remote gives a continuation token in the page's JSON body, at a path the connection states, and reads it back from a query parameter
/// the connection names (nextPageToken/pageToken, next_cursor/cursor) (FDW-4938). No token there, null or empty, ends the read.
/// </summary>
[TypeOption(typeof(HttpPagingStyles), "ContinuationToken")]
public sealed class ContinuationTokenStyle : HttpPagingStyleBase
{
    /// <summary>Initializes a new instance of the <see cref="ContinuationTokenStyle"/> class.</summary>
    public ContinuationTokenStyle()
        : base(
            "ContinuationToken",
            "Continuation token",
            "The remote gives a token in the page's JSON body and reads it back from a query parameter, both named by the connection",
            [HttpPagingProperties.TokenPath, HttpPagingProperties.TokenParameter, HttpPagingProperties.PageSizeParameter, HttpPagingProperties.PageSize, HttpPagingProperties.MaxPages],
            [HttpPagingProperties.TokenPath, HttpPagingProperties.TokenParameter])
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21013, 21015, 61014, 91010)]
    protected override Result<HttpPagingPlan> CreatePlan(HttpPagingSettings settings, HttpReadWindow window)
    {
        var fromStart = FromTheStart(settings, window.Skip);
        if (!fromStart.IsSuccess) return fromStart.PassUp<HttpPagingPlan>();
        var pageSize = SizeAskedFor(settings);
        if (!pageSize.HasSucceeded(out var pageSizeValue)) return pageSize.PassUp<HttpPagingPlan>();
        var maxPages = WholeNumber(settings, HttpPagingProperties.MaxPages, 1);
        if (!maxPages.HasSucceeded(out var maxPagesValue)) return maxPages.PassUp<HttpPagingPlan>();

        return Result<HttpPagingPlan>.Succeeded(new Tokens(
            Name, settings, pageSizeValue, maxPagesValue, window,
            Stated(settings, HttpPagingProperties.TokenPath)!, Stated(settings, HttpPagingProperties.TokenParameter)!));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21015, 91010)]
    protected override Result<HttpPagingWindow> CreateWindow(HttpPagingSettings settings, int skip, int? take)
        => SizedFromTheStart(settings, skip, take);

    private sealed class Tokens(string style, HttpPagingSettings settings, int pageSize, int maxPages, HttpReadWindow window, string path, string parameter)
        : LinkedPlan(style, settings, pageSize, maxPages, window)
    {
        public override bool ReadsBody => true;

        [ReturnsResultCodes(71012, 91010)]
        protected override Result<Uri?> NextPage(HttpPageOutcome outcome)
        {
            var token = JsonBodyPath.Text(ConnectionName, Logger, outcome.Page, outcome.Body, path);
            if (!token.HasSucceeded(out var tokenValue)) return token.PassUp<Uri?>();
            return string.IsNullOrWhiteSpace(tokenValue)
                ? Result<Uri?>.NoValue()
                : Result<Uri?>.Succeeded(HttpQuery.With(outcome.Request, (parameter, tokenValue)));
        }
    }
}
