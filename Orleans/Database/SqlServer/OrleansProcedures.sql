-- ============================================================
-- Orleans Stored Procedures for SQL Server
-- ============================================================
-- Stored procedures for Orleans Membership, Storage, and Reminders
-- ============================================================

USE [OrleansDB];
GO

-- ============================================================
-- MEMBERSHIP STORED PROCEDURES
-- ============================================================

-- Upsert membership entry
CREATE OR ALTER PROCEDURE UpsertMembershipEntry
    @DeploymentId NVARCHAR(150),
    @Address NVARCHAR(64),
    @Port INT,
    @Generation INT,
    @SiloName NVARCHAR(150),
    @HostName NVARCHAR(150),
    @Role NVARCHAR(150),
    @IAmAliveTime DATETIME2,
    @StartTime DATETIME2,
    @Version NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;

    MERGE OrleansMembershipTable AS target
    USING (VALUES (@DeploymentId, @Address, @Port, @Generation)) AS source (DeploymentId, Address, Port, Generation)
    ON target.DeploymentId = source.DeploymentId
        AND target.Address = source.Address
        AND target.Port = source.Port
        AND target.Generation = source.Generation
    WHEN MATCHED THEN
        UPDATE SET
            SiloName = @SiloName,
            HostName = @HostName,
            Role = @Role,
            IAmAliveTime = @IAmAliveTime,
            StartTime = @StartTime,
            Version = @Version,
            LastUpdateTime = GETDATE()
    WHEN NOT MATCHED THEN
        INSERT (DeploymentId, Address, Port, Generation, SiloName, HostName, Role, IAmAliveTime, StartTime, Version)
        VALUES (@DeploymentId, @Address, @Port, @Generation, @SiloName, @HostName, @Role, @IAmAliveTime, @StartTime, @Version);
END;
GO

-- Delete membership entry
CREATE OR ALTER PROCEDURE DeleteMembershipTableEntries
    @DeploymentId NVARCHAR(150),
    @Address NVARCHAR(64),
    @Port INT,
    @Generation INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM OrleansMembershipTable
    WHERE DeploymentId = @DeploymentId
        AND Address = @Address
        AND Port = @Port
        AND Generation = @Generation;
END;
GO

-- Read active membership
CREATE OR ALTER PROCEDURE ReadActiveMembershipTableEntries
    @DeploymentId NVARCHAR(150),
    @MaxIAmAliveTime DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    SELECT DeploymentId, Address, Port, Generation, SiloName, HostName, Role, IAmAliveTime, StartTime, Version
    FROM OrleansMembershipTable
    WHERE DeploymentId = @DeploymentId
        AND IAmAliveTime > @MaxIAmAliveTime;
END;
GO

-- Read all membership
CREATE OR ALTER PROCEDURE ReadAllMembershipTableEntries
    @DeploymentId NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT DeploymentId, Address, Port, Generation, SiloName, HostName, Role, IAmAliveTime, StartTime, Version
    FROM OrleansMembershipTable
    WHERE DeploymentId = @DeploymentId;
END;
GO

-- ============================================================
-- STORAGE STORED PROCEDURES
-- ============================================================

-- Read grain state
CREATE OR ALTER PROCEDURE ReadGrainState
    @grainId NVARCHAR(150),
    @grainType NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT grainId, grainType, grainStateEtag, payload, version, insertedOn, modifiedOn
    FROM OrleansStorage
    WHERE grainId = @grainId AND grainType = @grainType;
END;
GO

-- Write grain state (insert or update)
CREATE OR ALTER PROCEDURE WriteGrainState
    @grainId NVARCHAR(150),
    @grainType NVARCHAR(150),
    @grainStateEtag INT,
    @payload VARBINARY(MAX)
AS
BEGIN
    SET NOCOUNT ON;

    MERGE OrleansStorage AS target
    USING (VALUES (@grainId, @grainType)) AS source (grainId, grainType)
    ON target.grainId = source.grainId AND target.grainType = source.grainType
    WHEN MATCHED AND target.grainStateEtag = @grainStateEtag THEN
        UPDATE SET
            grainStateEtag = @grainStateEtag + 1,
            payload = @payload,
            version = version + 1,
            modifiedOn = GETDATE()
    WHEN NOT MATCHED THEN
        INSERT (grainId, grainType, grainStateEtag, payload)
        VALUES (@grainId, @grainType, @grainStateEtag, @payload);
END;
GO

-- Delete grain state
CREATE OR ALTER PROCEDURE DeleteGrainState
    @grainId NVARCHAR(150),
    @grainType NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM OrleansStorage
    WHERE grainId = @grainId AND grainType = @grainType;
END;
GO

-- ============================================================
-- REMINDERS STORED PROCEDURES
-- ============================================================

-- Upsert reminder
CREATE OR ALTER PROCEDURE UpsertReminder
    @ServiceId NVARCHAR(150),
    @GrainId NVARCHAR(150),
    @ReminderName NVARCHAR(150),
    @StartTime DATETIME,
    @Period INT,
    @GrainHash INT
AS
BEGIN
    SET NOCOUNT ON;

    MERGE OrleansRemindersTable AS target
    USING (VALUES (@ServiceId, @GrainId, @ReminderName)) AS source (ServiceId, GrainId, ReminderName)
    ON target.ServiceId = source.ServiceId
        AND target.GrainId = source.GrainId
        AND target.ReminderName = source.ReminderName
    WHEN MATCHED THEN
        UPDATE SET
            StartTime = @StartTime,
            Period = @Period,
            GrainHash = @GrainHash,
            Version = Version + 1
    WHEN NOT MATCHED THEN
        INSERT (ServiceId, GrainId, ReminderName, StartTime, Period, GrainHash)
        VALUES (@ServiceId, @GrainId, @ReminderName, @StartTime, @Period, @GrainHash);
END;
GO

-- Read reminders
CREATE OR ALTER PROCEDURE ReadReminders
    @ServiceId NVARCHAR(150),
    @GrainId NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ServiceId, GrainId, ReminderName, StartTime, Period, GrainHash, Version
    FROM OrleansRemindersTable
    WHERE ServiceId = @ServiceId AND GrainId = @GrainId;
END;
GO

-- Read range reminders (for scanning due reminders)
CREATE OR ALTER PROCEDURE ReadRangeReminders
    @ServiceId NVARCHAR(150),
    @StartTime DATETIME
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ServiceId, GrainId, ReminderName, StartTime, Period, GrainHash, Version
    FROM OrleansRemindersTable
    WHERE ServiceId = @ServiceId AND StartTime <= @StartTime;
END;
GO

-- Delete reminder
CREATE OR ALTER PROCEDURE DeleteReminder
    @ServiceId NVARCHAR(150),
    @GrainId NVARCHAR(150),
    @ReminderName NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM OrleansRemindersTable
    WHERE ServiceId = @ServiceId AND GrainId = @GrainId AND ReminderName = @ReminderName;
END;
GO

-- ============================================================
-- QUERY RESULTS STORED PROCEDURES
-- ============================================================

-- Write query result
CREATE OR ALTER PROCEDURE WriteQueryResult
    @Id UNIQUEIDENTIFIER,
    @QueryId UNIQUEIDENTIFIER,
    @ResultXml NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO OrleansQueryResults (Id, QueryId, ResultXml)
    VALUES (@Id, @QueryId, @ResultXml);
END;
GO

-- Read query results
CREATE OR ALTER PROCEDURE ReadQueryResults
    @QueryId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, QueryId, ResultXml, CreatedAt
    FROM OrleansQueryResults
    WHERE QueryId = @QueryId
    ORDER BY CreatedAt;
END;
GO

-- Delete query results
CREATE OR ALTER PROCEDURE DeleteQueryResults
    @QueryId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM OrleansQueryResults
    WHERE QueryId = @QueryId;
END;
GO

-- Cleanup old query results
CREATE OR ALTER PROCEDURE CleanupQueryResults
    @MaxAgeInDays INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM OrleansQueryResults
    WHERE CreatedAt < DATEADD(DAY, -@MaxAgeInDays, GETDATE());
END;
GO