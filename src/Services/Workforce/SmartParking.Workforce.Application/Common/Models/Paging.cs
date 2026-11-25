namespace SmartParking.Workforce.Application.Common.Models;

/// <summary>Cuts an already sorted list into one page (page from 1, page size 1–100, default 20).</summary>
public static class Paging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Returns the requested page; out-of-range values are clamped, a page past the end is empty.</summary>
    public static PagedResult<T> Of<T>(IReadOnlyList<T> all, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(1, page);
        var items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new PagedResult<T>(items, page, pageSize, all.Count);
    }
}
