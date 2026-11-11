-- ==============================================================================
-- Migration script: Copy Reservations from SmartParking_Parking to SmartParking_Booking
-- ==============================================================================

USE [SmartParking_Booking];
GO

PRINT 'Starting migration of Reservations from SmartParking_Parking...';

-- 1. Pre-check counts and total amounts in source database
DECLARE @SourceCount INT = 0;
DECLARE @SourceTotalAmount BIGINT = 0;

SELECT @SourceCount = COUNT(*), @SourceTotalAmount = ISNULL(SUM(TotalAmount), 0)
FROM [SmartParking_Parking].[dbo].[Reservations];

PRINT 'Source (SmartParking_Parking): ' + CAST(@SourceCount AS NVARCHAR(20)) + ' rows, TotalAmount = ' + CAST(@SourceTotalAmount AS NVARCHAR(30)) + ' VND';

-- 2. Insert records into SmartParking_Booking
SET IDENTITY_INSERT [dbo].[Reservations] OFF;

INSERT INTO [SmartParking_Booking].[dbo].[Reservations]
(
    [Id],
    [ReservationCode],
    [ParkingLotId],
    [ParkingLotName],
    [FloorId],
    [ZoneId],
    [SlotId],
    [SlotCode],
    [UserId],
    [PlateNumber],
    [VehicleType],
    [Status],
    [TotalAmount],
    [BookingType],
    [StartTime],
    [EndTime],
    [HoldExpiresAt],
    [ConfirmedAt],
    [CancelledAt],
    [FailureReason],
    [CreatedAt],
    [UpdatedAt]
)
SELECT
    src.[Id],
    src.[ReservationCode],
    src.[ParkingLotId],
    lot.[Name] AS [ParkingLotName],
    src.[FloorId],
    src.[ZoneId],
    src.[SlotId],
    src.[SlotCode],
    src.[UserId],
    src.[PlateNumber],
    src.[VehicleType],
    src.[Status],
    src.[TotalAmount],
    src.[BookingType],
    src.[StartTime],
    src.[EndTime],
    src.[HoldExpiresAt],
    src.[ConfirmedAt],
    src.[CancelledAt],
    NULL AS [FailureReason],
    src.[CreatedAt],
    src.[UpdatedAt]
FROM [SmartParking_Parking].[dbo].[Reservations] src
LEFT JOIN [SmartParking_Parking].[dbo].[ParkingLots] lot ON src.[ParkingLotId] = lot.[Id]
WHERE NOT EXISTS (
    SELECT 1 FROM [SmartParking_Booking].[dbo].[Reservations] dst WHERE dst.[Id] = src.[Id]
);

-- 3. Post-check counts and total amounts in destination database
DECLARE @DestCount INT = 0;
DECLARE @DestTotalAmount BIGINT = 0;

SELECT @DestCount = COUNT(*), @DestTotalAmount = ISNULL(SUM(TotalAmount), 0)
FROM [SmartParking_Booking].[dbo].[Reservations];

PRINT 'Destination (SmartParking_Booking): ' + CAST(@DestCount AS NVARCHAR(20)) + ' rows, TotalAmount = ' + CAST(@DestTotalAmount AS NVARCHAR(30)) + ' VND';

IF (@DestCount >= @SourceCount AND @DestTotalAmount >= @SourceTotalAmount)
BEGIN
    PRINT 'Migration completed successfully with data integrity verified.';
END
ELSE
BEGIN
    PRINT 'WARNING: Row count or total amount mismatch. Please inspect source and destination records.';
END
GO
