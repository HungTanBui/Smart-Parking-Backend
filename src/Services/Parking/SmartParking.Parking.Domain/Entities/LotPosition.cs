namespace SmartParking.Parking.Domain.Entities;

/// <summary>
/// A duty position staff can be assigned to at one parking lot (e.g. "Cổng vào", "Khu sạc EV").
/// Positions are never deleted once created, only deactivated, so old assignments keep their history.
/// </summary>
public class LotPosition
{
    public const int NameMaxLength = 50;

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;

    private LotPosition()
    {
    }

    /// <summary>Creates an active position for a parking lot.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="name">The position name.</param>
    /// <param name="sortOrder">Display order (smaller first).</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A validated position.</returns>
    public static LotPosition Create(Guid parkingLotId, string name, int sortOrder, DateTimeOffset createdAt)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        return new LotPosition
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            Name = ValidName(name),
            SortOrder = ValidSortOrder(sortOrder),
            IsActive = true,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>Renames or reorders the position.</summary>
    /// <param name="name">The new name.</param>
    /// <param name="sortOrder">The new display order.</param>
    public void Update(string name, int sortOrder)
    {
        Name = ValidName(name);
        SortOrder = ValidSortOrder(sortOrder);
    }

    /// <summary>Stops offering the position for new assignments.</summary>
    public void Deactivate() => IsActive = false;

    /// <summary>Offers the position again for new assignments.</summary>
    public void Activate() => IsActive = true;

    private static string ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            throw new ArgumentException($"Position name must contain between 1 and {NameMaxLength} characters.", nameof(name));
        }

        return name.Trim();
    }

    private static int ValidSortOrder(int sortOrder)
    {
        if (sortOrder is < 0 or > 999)
        {
            throw new ArgumentException("Sort order must be between 0 and 999.", nameof(sortOrder));
        }

        return sortOrder;
    }
}
