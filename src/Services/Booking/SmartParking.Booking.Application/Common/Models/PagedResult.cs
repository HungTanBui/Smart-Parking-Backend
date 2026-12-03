namespace SmartParking.Booking.Application.Common.Models;

/// <summary>
/// Generic paginated result wrapper.
/// </summary>
/// <typeparam name="T">Type of items in the page.</typeparam>
/// <param name="Items">List of items for the requested page.</param>
/// <param name="Page">Current 1-based page number.</param>
/// <param name="PageSize">Number of items per page.</param>
/// <param name="TotalCount">Total number of records across all pages.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>
    /// Gets the total number of pages calculated from TotalCount and PageSize.
    /// </summary>
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
