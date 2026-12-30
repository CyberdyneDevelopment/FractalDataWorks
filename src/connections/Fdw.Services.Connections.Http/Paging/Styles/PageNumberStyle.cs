using System;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Connections.Http.Logging;

namespace Fdw.Services.Connections.Http.Paging.Styles;

/// <summary>
/// The remote pages by a page number and a page size in the query string (page/per_page, page[number]/page[size]) (FDW-4938). The connection
/// states both parameter names and the number of the remote's first page. An empty page is the end.
/// </summary>
/// <remarks>
/// <para>
/// A remote that answers a page past the last with an error, not an empty page, cannot be read to its end by asking until a page is empty: the connection
/// then states the path of the total number of pages in the body (<see cref="HttpPagingProperties.TotalPagesPath"/>), and the read ends on the last of them.
/// No page is taken to be the last because it holds fewer rows than were asked for: a remote that caps its page size below the size asked would be cut short.
/// A body that states no whole number of pages at that path fails the read, naming the path; no page count is guessed.
/// </para>
/// <para>
/// A window can be asked for only when it starts on a page boundary: a query that skips a number of rows that is not a whole number of pages
/// is refused, never rounded to the page it falls in (which returned rows the query did not ask for).
/// </para>
/// </remarks>
[TypeOption(typeof(HttpPagingStyles), "PageNumber")]
public sealed class PageNumberStyle : HttpPagingStyleBase
{
    /// <summary>Initializes a new instance of the <see cref="PageNumberStyle"/> class.</summary>
    public PageNumberStyle()
        : base(
            "PageNumber",
            "Page number",
            "The remote pages by a page number and a page size, in query parameters the connection names, counting pages from the first page number it states",
            [HttpPagingProperties.PageNumberParameter, HttpPagingProperties.PageSizeParameter, HttpPagingProperties.FirstPageNumber, HttpPagingProperties.PageSize, HttpPagingProperties.MaxPages, HttpPagingProperties.TotalPagesPath],
            [HttpPagingProperties.PageNumberParameter, HttpPagingProperties.PageSizeParameter, HttpPagingProperties.FirstPageNumber])
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21013, 21015, 61014, 91010)]
    protected override Result<HttpPagingPlan> CreatePlan(HttpPagingSettings settings, HttpReadWindow window)
    {
        var pageSize = WholeNumber(settings, HttpPagingProperties.PageSize, 1);
        if (!pageSize.HasSucceeded(out var pageSizeValue)) return pageSize.PassUp<HttpPagingPlan>();
        var maxPages = WholeNumber(settings, HttpPagingProperties.MaxPages, 1);
        if (!maxPages.HasSucceeded(out var maxPagesValue)) return maxPages.PassUp<HttpPagingPlan>();
        var first = WholeNumber(settings, HttpPagingProperties.FirstPageNumber, 0);
        if (!first.HasSucceeded(out var firstValue)) return first.PassUp<HttpPagingPlan>();
        var start = StartPage(settings, firstValue, window.Skip, pageSizeValue);
        if (!start.HasSucceeded(out var startValue)) return start.PassUp<HttpPagingPlan>();

        return Result<HttpPagingPlan>.Succeeded(new Numbered(
            Name, settings, pageSizeValue, maxPagesValue, window, startValue,
            Stated(settings, HttpPagingProperties.PageNumberParameter)!, Stated(settings, HttpPagingProperties.PageSizeParameter)!,
            firstValue, Stated(settings, HttpPagingProperties.TotalPagesPath)));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21013, 21015, 61014, 91010)]
    protected override Result<HttpPagingWindow> CreateWindow(HttpPagingSettings settings, int skip, int? take)
    {
        if (take is not int size || size < 1)
            return Failure.From(HttpPagingLog<HttpPagingSettings>.PagingWindowNotAddressable(
                settings.Logger, settings.ConnectionName, Name, skip, "it asks for a page by its size, and the query takes no number of rows"));

        var first = WholeNumber(settings, HttpPagingProperties.FirstPageNumber, 0);
        if (!first.HasSucceeded(out var firstValue)) return first.PassUp<HttpPagingWindow>();
        var start = StartPage(settings, firstValue, skip, size);
        if (!start.HasSucceeded(out var startValue)) return start.PassUp<HttpPagingWindow>();

        return Result<HttpPagingWindow>.Succeeded(new HttpPagingWindow(
            [
                (Stated(settings, HttpPagingProperties.PageNumberParameter)!, startValue.ToString(CultureInfo.InvariantCulture)),
                (Stated(settings, HttpPagingProperties.PageSizeParameter)!, size.ToString(CultureInfo.InvariantCulture)),
            ],
            0,
            take));
    }

    [ReturnsResultCodes(21015)]
    private Result<long> StartPage(HttpPagingSettings settings, int firstPage, int skip, int pageSize)
        => skip % pageSize == 0
            ? Result<long>.Succeeded(firstPage + ((long)skip / pageSize))
            : Failure.From(HttpPagingLog<HttpPagingSettings>.PagingWindowNotAddressable(
                settings.Logger, settings.ConnectionName, Name, skip,
                $"it is not a whole number of pages of {pageSize}, and a page number cannot start inside a page"));

    private sealed class Numbered(
        string style, HttpPagingSettings settings, int pageSize, int maxPages, HttpReadWindow window, long startPage, string numberName, string sizeName,
        int firstPage, string? totalPagesPath)
        : HttpPagingPlan(style, settings, pageSize, maxPages, window)
    {
        private long _page = startPage;

        public override bool ReadsBody => totalPagesPath is not null;

        public override Uri FirstPage(Uri request) => At(request);

        [ReturnsResultCodes(71012, 91010)]
        protected override Result<Uri?> NextPage(HttpPageOutcome outcome)
        {
            if (outcome.Rows == 0)
                return Result<Uri?>.NoValue();

            if (totalPagesPath is not null)
            {
                var total = TotalPages(outcome, totalPagesPath);
                if (!total.HasSucceeded(out var totalValue))
                    return total.PassUp<Uri?>();

                if (_page >= firstPage + totalValue - 1)
                    return Result<Uri?>.NoValue();
            }

            _page++;
            return Result<Uri?>.Succeeded(At(outcome.Request));
        }

        [ReturnsResultCodes(71012, 91010)]
        private Result<long> TotalPages(HttpPageOutcome outcome, string path)
        {
            var text = JsonBodyPath.Text(ConnectionName, Logger, outcome.Page, outcome.Body, path);
            if (!text.HasSucceeded(out var textValue))
                return text.PassUp<long>();

            return textValue is { } digits && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var total)
                ? Result<long>.Succeeded(total)
                : Failure.From(HttpPagingLog<HttpPagingSettings>.PageBodyUnreadable(Logger, ConnectionName, outcome.Page, path, "it holds no whole number of pages"));
        }

        private Uri At(Uri request) => HttpQuery.With(
            request,
            (numberName, _page.ToString(CultureInfo.InvariantCulture)),
            (sizeName, PageSize.ToString(CultureInfo.InvariantCulture)));
    }
}
