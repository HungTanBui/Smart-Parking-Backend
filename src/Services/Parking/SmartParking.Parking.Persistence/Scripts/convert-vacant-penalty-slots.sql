-- Run on a restored copy first. Keep a backup and review active and future bookings
-- in the Booking service before approving a lot. Leave unresolved legacy holds in place.
DECLARE @ParkingLotId uniqueidentifier = NULL;
DECLARE @Apply bit = 0;

IF @ParkingLotId IS NULL AND @Apply = 1
    THROW 50001, 'Specify one parking lot before applying the conversion.', 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;

SELECT s.Id, s.ParkingLotId, s.SlotCode, s.Status, s.PendingStatus,
       s.IsPenaltySlot, z.IsPenaltyZone,
       CASE WHEN s.Status = 0 AND s.PendingStatus IS NULL
                 AND s.ReservedByUserId IS NULL AND s.ReservedByReservationId IS NULL
                 AND s.ReservedUntil IS NULL AND s.CurrentPlateNumber IS NULL
            THEN 'Convert to Unavailable' ELSE 'Review separately' END AS Action
FROM dbo.ParkingSlots AS s
LEFT JOIN dbo.ParkingZones AS z ON z.Id = s.ZoneId
WHERE s.IsActive = 1
  AND (s.IsPenaltySlot = 1 OR z.IsPenaltyZone = 1)
  AND (@ParkingLotId IS NULL OR s.ParkingLotId = @ParkingLotId);

SELECT COUNT(*) AS BeforeTotalPenaltySlots,
       SUM(CASE WHEN s.Status = 0 AND s.PendingStatus IS NULL
                     AND s.ReservedByUserId IS NULL AND s.ReservedByReservationId IS NULL
                     AND s.ReservedUntil IS NULL AND s.CurrentPlateNumber IS NULL
                THEN 1 ELSE 0 END) AS EligibleVacantCount,
       SUM(CASE WHEN NOT (s.Status = 0 AND s.PendingStatus IS NULL
                          AND s.ReservedByUserId IS NULL AND s.ReservedByReservationId IS NULL
                          AND s.ReservedUntil IS NULL AND s.CurrentPlateNumber IS NULL)
                THEN 1 ELSE 0 END) AS SkippedConstrainedCount
FROM dbo.ParkingSlots AS s
LEFT JOIN dbo.ParkingZones AS z ON z.Id = s.ZoneId
WHERE s.IsActive = 1
  AND (s.IsPenaltySlot = 1 OR z.IsPenaltyZone = 1)
  AND (@ParkingLotId IS NULL OR s.ParkingLotId = @ParkingLotId);

IF @Apply = 1
BEGIN
    DECLARE @Converted TABLE (SlotId uniqueidentifier PRIMARY KEY);

    UPDATE s
       SET Status = 4,
           IsPenaltySlot = 0,
           LastStatusChangedAt = SYSUTCDATETIME()
    OUTPUT inserted.Id INTO @Converted
    FROM dbo.ParkingSlots AS s
    LEFT JOIN dbo.ParkingZones AS z ON z.Id = s.ZoneId
    WHERE s.IsActive = 1 AND s.ParkingLotId = @ParkingLotId
      AND (s.IsPenaltySlot = 1 OR z.IsPenaltyZone = 1)
      AND s.Status = 0 AND s.PendingStatus IS NULL
      AND s.ReservedByUserId IS NULL AND s.ReservedByReservationId IS NULL
      AND s.ReservedUntil IS NULL AND s.CurrentPlateNumber IS NULL;

    INSERT INTO dbo.SlotStatusHistories (SlotId, OldStatus, NewStatus, ChangedReason, TriggeredBy, ChangedAt)
    SELECT SlotId, 0, 4, N'Đổi ô phạt trống sang Vô hiệu', N'Sprint6', SYSUTCDATETIME()
    FROM @Converted;

    -- Preserve the old zone flag while it still protects legacy active or held slots.
    UPDATE z SET IsPenaltyZone = 0
    FROM dbo.ParkingZones AS z
    WHERE z.ParkingLotId = @ParkingLotId AND z.IsPenaltyZone = 1
      AND NOT EXISTS (
          SELECT 1 FROM dbo.ParkingSlots AS s
          WHERE s.ZoneId = z.Id AND s.IsActive = 1 AND s.Status <> 4
      );

    SELECT COUNT(*) AS ConvertedCount FROM @Converted;

    SELECT COUNT(*) AS RemainingPenaltySlots
    FROM dbo.ParkingSlots AS s
    LEFT JOIN dbo.ParkingZones AS z ON z.Id = s.ZoneId
    WHERE s.IsActive = 1 AND s.ParkingLotId = @ParkingLotId
      AND (s.IsPenaltySlot = 1 OR z.IsPenaltyZone = 1);

    COMMIT TRANSACTION;
END
ELSE
    ROLLBACK TRANSACTION;

/*
-- Idempotent rollback/restore script on a test copy for a given @ParkingLotId:
DECLARE @RestoreLotId uniqueidentifier = NULL;
IF @RestoreLotId IS NOT NULL
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    UPDATE s
       SET Status = 0,
           IsPenaltySlot = 1,
           LastStatusChangedAt = SYSUTCDATETIME()
    FROM dbo.ParkingSlots AS s
    WHERE s.ParkingLotId = @RestoreLotId
      AND s.Status = 4
      AND EXISTS (
          SELECT 1 FROM dbo.SlotStatusHistories AS h
          WHERE h.SlotId = s.Id
            AND h.ChangedReason = N'Đổi ô phạt trống sang Vô hiệu'
            AND h.TriggeredBy = N'Sprint6'
      );

    COMMIT TRANSACTION;
END
*/
