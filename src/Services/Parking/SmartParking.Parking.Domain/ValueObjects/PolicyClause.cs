namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// One numbered clause of a parking policy. <see cref="Body"/> is plain text; only <c>**bold**</c> and line breaks
/// carry meaning, so no HTML is ever stored.
/// </summary>
/// <param name="Title">Short heading of the clause.</param>
/// <param name="Body">Plain-text content of the clause.</param>
public sealed record PolicyClause(string Title, string Body);
