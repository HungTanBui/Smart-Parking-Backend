-- Copies the shift data that used to live in the Parking database into the Workforce database.
-- Run it ONCE per environment BEFORE Parking applies migration MoveShiftsToWorkforce (that migration drops the
-- 8 tables from the Parking database). Safe to re-run: rows already copied (same Id) are skipped.
-- Order: 1) migrate the Workforce DB WITHOUT demo data (start Workforce once with DemoData__Enabled=false, or
--    dotnet ef database update); 2) run this script; 3) start Workforce and Parking normally (the demo seed only adds
--    what is missing).
--
-- sqlcmd -S <server> -E -I -i copy-shifts-to-workforce.sql -v ParkingDb="SmartParking_Parking" WorkforceDb="SmartParking_Workforce"
-- (Docker: sqlcmd -S localhost,1433 -U sa -P <password> -I -i ... with the same -v values.)
-- Both -v values are required (a :setvar here would override them).
:on error exit

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'[$(ParkingDb)].dbo.Shifts') IS NULL
BEGIN
    PRINT N'Nothing to copy: Parking DB $(ParkingDb) has no Shifts table (already moved, or a new database).';
    RETURN;
END;

IF OBJECT_ID(N'[$(WorkforceDb)].dbo.Shifts') IS NULL
    THROW 50001, N'Workforce DB $(WorkforceDb) is not migrated yet: start Workforce once with DemoData__Enabled=false (or run dotnet ef database update), then run this script.', 1;

-- Rows the Workforce service created on its own (Development demo seed) would clash with the copied ones
-- (unique position names per lot). Copy first, then let the service seed: it only fills what is missing.
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[LotPositions] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[LotPositions] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table LotPositions, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[Shifts] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[Shifts] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table Shifts, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[ShiftAssignments] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[ShiftAssignments] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table ShiftAssignments, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[Attendances] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[Attendances] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table Attendances, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendanceCorrections] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[AttendanceCorrections] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table AttendanceCorrections, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendanceChangeLogs] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[AttendanceChangeLogs] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table AttendanceChangeLogs, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendancePeriodLocks] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[AttendancePeriodLocks] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table AttendancePeriodLocks, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;
IF EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[FaceEnrollments] AS w WHERE NOT EXISTS (SELECT 1 FROM [$(ParkingDb)].dbo.[FaceEnrollments] AS p WHERE p.[Id] = w.[Id]))
    THROW 50002, N'Workforce DB $(WorkforceDb), table FaceEnrollments, already has rows that did not come from Parking (demo seed?). Recreate the Workforce database, migrate it without demo data (DemoData__Enabled=false), run this script, then start the service normally.', 1;

BEGIN TRANSACTION;

INSERT INTO [$(WorkforceDb)].dbo.[LotPositions] ([Id], [ParkingLotId], [Name], [SortOrder], [IsActive], [CreatedAt])
SELECT src.[Id], src.[ParkingLotId], src.[Name], src.[SortOrder], src.[IsActive], src.[CreatedAt]
FROM [$(ParkingDb)].dbo.[LotPositions] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[LotPositions] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'LotPositions: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[Shifts] ([Id], [ParkingLotId], [Name], [StartTime], [EndTime], [BreakMinutes], [BreakStartTime], [IsActive], [CreatedAt])
SELECT src.[Id], src.[ParkingLotId], src.[Name], src.[StartTime], src.[EndTime], src.[BreakMinutes], src.[BreakStartTime], src.[IsActive], src.[CreatedAt]
FROM [$(ParkingDb)].dbo.[Shifts] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[Shifts] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'Shifts: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[ShiftAssignments] ([Id], [ShiftId], [ParkingLotId], [StaffUserId], [WorkDate], [PositionId], [PositionName], [Note], [StartsAt], [EndsAt], [BreakMinutes], [BreakStartsAt], [AssignedBy], [CreatedAt])
SELECT src.[Id], src.[ShiftId], src.[ParkingLotId], src.[StaffUserId], src.[WorkDate], src.[PositionId], src.[PositionName], src.[Note], src.[StartsAt], src.[EndsAt], src.[BreakMinutes], src.[BreakStartsAt], src.[AssignedBy], src.[CreatedAt]
FROM [$(ParkingDb)].dbo.[ShiftAssignments] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[ShiftAssignments] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'ShiftAssignments: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[Attendances] ([Id], [ShiftAssignmentId], [ParkingLotId], [StaffUserId], [ClockInAt], [ClockOutAt], [ClockInLatitude], [ClockInLongitude], [ClockInDistanceMeters], [ClockInOutsideGeofence], [ClockOutLatitude], [ClockOutLongitude], [ClockOutDistanceMeters], [ClockOutOutsideGeofence], [ClockInFace], [ClockInFaceScore], [ClockOutFace], [ClockOutFaceScore], [ReviewStatus], [ReviewedBy], [ReviewedAt], [ReviewNote], [CreatedAt], [UpdatedAt])
SELECT src.[Id], src.[ShiftAssignmentId], src.[ParkingLotId], src.[StaffUserId], src.[ClockInAt], src.[ClockOutAt], src.[ClockInLatitude], src.[ClockInLongitude], src.[ClockInDistanceMeters], src.[ClockInOutsideGeofence], src.[ClockOutLatitude], src.[ClockOutLongitude], src.[ClockOutDistanceMeters], src.[ClockOutOutsideGeofence], src.[ClockInFace], src.[ClockInFaceScore], src.[ClockOutFace], src.[ClockOutFaceScore], src.[ReviewStatus], src.[ReviewedBy], src.[ReviewedAt], src.[ReviewNote], src.[CreatedAt], src.[UpdatedAt]
FROM [$(ParkingDb)].dbo.[Attendances] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[Attendances] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'Attendances: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[AttendanceCorrections] ([Id], [ShiftAssignmentId], [StaffUserId], [ParkingLotId], [RequestedClockIn], [RequestedClockOut], [Reason], [Status], [CreatedAt], [ReviewedBy], [ReviewedAt], [ReviewNote])
SELECT src.[Id], src.[ShiftAssignmentId], src.[StaffUserId], src.[ParkingLotId], src.[RequestedClockIn], src.[RequestedClockOut], src.[Reason], src.[Status], src.[CreatedAt], src.[ReviewedBy], src.[ReviewedAt], src.[ReviewNote]
FROM [$(ParkingDb)].dbo.[AttendanceCorrections] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendanceCorrections] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'AttendanceCorrections: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[AttendanceChangeLogs] ([Id], [ShiftAssignmentId], [ChangedBy], [ChangedAt], [OldClockIn], [OldClockOut], [NewClockIn], [NewClockOut], [Reason], [Source])
SELECT src.[Id], src.[ShiftAssignmentId], src.[ChangedBy], src.[ChangedAt], src.[OldClockIn], src.[OldClockOut], src.[NewClockIn], src.[NewClockOut], src.[Reason], src.[Source]
FROM [$(ParkingDb)].dbo.[AttendanceChangeLogs] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendanceChangeLogs] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'AttendanceChangeLogs: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[AttendancePeriodLocks] ([Id], [ParkingLotId], [FromDate], [ToDate], [LockedBy], [LockedAt])
SELECT src.[Id], src.[ParkingLotId], src.[FromDate], src.[ToDate], src.[LockedBy], src.[LockedAt]
FROM [$(ParkingDb)].dbo.[AttendancePeriodLocks] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[AttendancePeriodLocks] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'AttendancePeriodLocks: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

INSERT INTO [$(WorkforceDb)].dbo.[FaceEnrollments] ([Id], [StaffUserId], [EncryptedTemplate], [Status], [ConsentAt], [CreatedAt], [ReviewedBy], [ReviewedAt], [RejectReason], [EncryptedPhotos])
SELECT src.[Id], src.[StaffUserId], src.[EncryptedTemplate], src.[Status], src.[ConsentAt], src.[CreatedAt], src.[ReviewedBy], src.[ReviewedAt], src.[RejectReason], src.[EncryptedPhotos]
FROM [$(ParkingDb)].dbo.[FaceEnrollments] AS src
WHERE NOT EXISTS (SELECT 1 FROM [$(WorkforceDb)].dbo.[FaceEnrollments] AS dst WHERE dst.[Id] = src.[Id]);
PRINT N'FaceEnrollments: ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' rows copied';

COMMIT TRANSACTION;

-- Check: every table should have at least as many rows in Workforce as in Parking.
SELECT x.TableName, x.InParking, x.InWorkforce FROM (
SELECT N'LotPositions', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[LotPositions]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[LotPositions])
UNION ALL SELECT N'Shifts', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[Shifts]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[Shifts])
UNION ALL SELECT N'ShiftAssignments', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[ShiftAssignments]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[ShiftAssignments])
UNION ALL SELECT N'Attendances', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[Attendances]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[Attendances])
UNION ALL SELECT N'AttendanceCorrections', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[AttendanceCorrections]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[AttendanceCorrections])
UNION ALL SELECT N'AttendanceChangeLogs', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[AttendanceChangeLogs]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[AttendanceChangeLogs])
UNION ALL SELECT N'AttendancePeriodLocks', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[AttendancePeriodLocks]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[AttendancePeriodLocks])
UNION ALL SELECT N'FaceEnrollments', (SELECT COUNT(*) FROM [$(ParkingDb)].dbo.[FaceEnrollments]), (SELECT COUNT(*) FROM [$(WorkforceDb)].dbo.[FaceEnrollments])
) AS x(TableName, InParking, InWorkforce);
