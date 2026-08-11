-- ============================================================
-- Orleans Query Definitions for SQL Server
-- ============================================================
-- This script populates the OrleansQuery table with the SQL statements
-- that Orleans ADO.NET requires for Clustering, Storage, and Reminders.
-- These definitions are loaded by Orleans at runtime via the
-- GetQueriesKey query: "SELECT QueryKey, QueryText FROM OrleansQuery".
-- Each INSERT uses WHERE NOT EXISTS so it is safe to run multiple times.
-- ============================================================

USE [Orleans];
GO

-- ============================================================
-- CLUSTERING QUERIES
-- ============================================================

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'InsertMembershipVersionKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	UPDATE OrleansMembershipVersionTable
	SET Timestamp = GETUTCDATE(), Version = Version + 1
	WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;

	INSERT INTO OrleansMembershipVersionTable
	(
		DeploymentId,
		Timestamp,
		Version
	)
	SELECT
		@DeploymentId,
		GETUTCDATE(),
		1
	WHERE NOT EXISTS
	(
		SELECT 1 FROM OrleansMembershipVersionTable
		WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
	);

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'InsertMembershipVersionKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'UpdateIAmAlivetimeKey',
	'UPDATE OrleansMembershipTable
	SET
		IAmAliveTime = @IAmAliveTime
	WHERE
		DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND Address = @Address AND @Address IS NOT NULL
		AND Port = @Port AND @Port IS NOT NULL
		AND Generation = @Generation AND @Generation IS NOT NULL;

	SELECT @@ROWCOUNT;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'UpdateIAmAlivetimeKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'InsertMembershipKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	INSERT INTO OrleansMembershipTable
	(
		DeploymentId,
		Address,
		Port,
		Generation,
		SiloName,
		HostName,
		Role,
		Status,
		ProxyPort,
		SuspectTimes,
		StartTime,
		IAmAliveTime,
		Version
	)
	VALUES
	(
		@DeploymentId,
		@Address,
		@Port,
		@Generation,
		@SiloName,
		@HostName,
		@Role,
		@Status,
		@ProxyPort,
		@SuspectTimes,
		@StartTime,
		@IAmAliveTime,
		@Version
	);

	UPDATE OrleansMembershipVersionTable
	SET
		Timestamp = GETUTCDATE(),
		Version = Version + 1
	WHERE
		DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND Version = @Version AND @Version IS NOT NULL
		AND @@ROWCOUNT > 0;

	SET @ROWCOUNT = @@ROWCOUNT;

	IF @ROWCOUNT = 0
		ROLLBACK TRANSACTION
	ELSE
		COMMIT TRANSACTION
	SELECT @ROWCOUNT;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'InsertMembershipKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'UpdateMembershipKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	UPDATE OrleansMembershipVersionTable
	SET
		Timestamp = GETUTCDATE(),
		Version = Version + 1
	WHERE
		DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND Version = @Version AND @Version IS NOT NULL;

	UPDATE OrleansMembershipTable
	SET
		Status = @Status,
		SuspectTimes = @SuspectTimes,
		IAmAliveTime = @IAmAliveTime
	WHERE
		DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND Address = @Address AND @Address IS NOT NULL
		AND Port = @Port AND @Port IS NOT NULL
		AND Generation = @Generation AND @Generation IS NOT NULL
		AND @@ROWCOUNT > 0;

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'UpdateMembershipKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'GatewaysQueryKey',
	'SELECT
		Address,
		ProxyPort,
		Generation
	FROM
		OrleansMembershipTable
	WHERE
		DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND Status = @Status AND @Status IS NOT NULL
		AND ProxyPort > 0;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'GatewaysQueryKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'MembershipReadRowKey',
	'SELECT
		v.DeploymentId,
		m.Address,
		m.Port,
		m.Generation,
		m.SiloName,
		m.HostName,
		m.Status,
		m.ProxyPort,
		m.SuspectTimes,
		m.StartTime,
		m.IAmAliveTime,
		v.Version
	FROM
		OrleansMembershipVersionTable v
		-- This ensures the version table will returned even if there is no matching membership row.
		LEFT OUTER JOIN OrleansMembershipTable m ON v.DeploymentId = m.DeploymentId
		AND Address = @Address AND @Address IS NOT NULL
		AND Port = @Port AND @Port IS NOT NULL
		AND Generation = @Generation AND @Generation IS NOT NULL
	WHERE
		v.DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'MembershipReadRowKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'MembershipReadAllKey',
	'SELECT
		v.DeploymentId,
		m.Address,
		m.Port,
		m.Generation,
		m.SiloName,
		m.HostName,
		m.Status,
		m.ProxyPort,
		m.SuspectTimes,
		m.StartTime,
		m.IAmAliveTime,
		v.Version
	FROM
		OrleansMembershipVersionTable v LEFT OUTER JOIN OrleansMembershipTable m
		ON v.DeploymentId = m.DeploymentId
	WHERE
		v.DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'MembershipReadAllKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'DeleteMembershipTableEntriesKey',
	'DELETE FROM OrleansMembershipTable
	WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
	DELETE FROM OrleansMembershipVersionTable
	WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'DeleteMembershipTableEntriesKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'CleanupDefunctSiloEntriesKey',
	'DELETE FROM OrleansMembershipTable
	WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
		AND IAmAliveTime < @IAmAliveTime AND @IAmAliveTime IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'CleanupDefunctSiloEntriesKey'
);

-- ============================================================
-- MEMBERSHIP VERSION TABLE (required by clustering queries)
-- ============================================================

IF OBJECT_ID(N'[OrleansMembershipVersionTable]', 'U') IS NULL
CREATE TABLE OrleansMembershipVersionTable
(
	DeploymentId NVARCHAR(150) NOT NULL,
	Timestamp    DATETIME2     NOT NULL,
	Version      INT           NOT NULL,
	CONSTRAINT PK_OrleansMembershipVersionTable PRIMARY KEY (DeploymentId)
);
GO

-- ============================================================
-- PERSISTENCE QUERIES
-- ============================================================

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'WriteToStorageKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	INSERT INTO OrleansStorage
	(
		grainId,
		grainType,
		grainStateEtag,
		payload,
		version,
		insertedOn,
		modifiedOn
	)
	VALUES
	(
		@grainId,
		@grainType,
		@grainStateEtag,
		@payload,
		0,
		GETUTCDATE(),
		GETUTCDATE()
	);

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'WriteToStorageKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'ReadFromStorageKey',
	'SELECT
		grainId,
		grainType,
		grainStateEtag,
		payload,
		version,
		insertedOn,
		modifiedOn
	FROM
		OrleansStorage
	WHERE
		grainId = @grainId AND @grainId IS NOT NULL
		AND grainType = @grainType AND @grainType IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'ReadFromStorageKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'ClearStorageKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	DELETE FROM OrleansStorage
	WHERE grainId = @grainId AND @grainId IS NOT NULL
		AND grainType = @grainType AND @grainType IS NOT NULL
		AND grainStateEtag = @grainStateEtag AND @grainStateEtag IS NOT NULL;

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'ClearStorageKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'UpdateStorageKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	UPDATE OrleansStorage
	SET
		grainStateEtag = @grainStateEtag,
		payload = @payload,
		version = version + 1,
		modifiedOn = GETUTCDATE()
	WHERE
		grainId = @grainId AND @grainId IS NOT NULL
		AND grainType = @grainType AND @grainType IS NOT NULL
		AND grainStateEtag = @etag AND @etag IS NOT NULL;

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'UpdateStorageKey'
);

-- ============================================================
-- REMINDERS QUERIES
-- ============================================================

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'ReadReminderRowsKey',
	'SELECT
		ReminderName,
		StartTime,
		Period,
		GrainHash,
		Version
	FROM OrleansRemindersTable
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND GrainId = @GrainId AND @GrainId IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'ReadReminderRowsKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'ReadRangeRemindersKey',
	'SELECT
		ReminderName,
		StartTime,
		Period,
		GrainHash,
		Version
	FROM OrleansRemindersTable
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND StartTime <= @BeginTime AND @BeginTime IS NOT NULL
		AND StartTime > @EndTime AND @EndTime IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'ReadRangeRemindersKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'ReadReminderKey',
	'SELECT
		ReminderName,
		StartTime,
		Period,
		GrainHash,
		Version
	FROM OrleansRemindersTable
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND GrainId = @GrainId AND @GrainId IS NOT NULL
		AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'ReadReminderKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'UpsertReminderRowKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	UPDATE OrleansRemindersTable
	SET
		StartTime = @StartTime,
		Period = @Period,
		GrainHash = @GrainHash,
		Version = Version + 1
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND GrainId = @GrainId AND @GrainId IS NOT NULL
		AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;

	INSERT INTO OrleansRemindersTable
	(
		ServiceId,
		GrainId,
		ReminderName,
		StartTime,
		Period,
		GrainHash,
		Version
	)
	SELECT
		@ServiceId,
		@GrainId,
		@ReminderName,
		@StartTime,
		@Period,
		@GrainHash,
		1
	WHERE NOT EXISTS
	(
		SELECT 1 FROM OrleansRemindersTable
		WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
			AND GrainId = @GrainId AND @GrainId IS NOT NULL
			AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL
	);

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'UpsertReminderRowKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'DeleteReminderRowKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	DELETE FROM OrleansRemindersTable
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND GrainId = @GrainId AND @GrainId IS NOT NULL
		AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'DeleteReminderRowKey'
);

INSERT INTO OrleansQuery(QueryKey, QueryText)
SELECT
	'DeleteReminderRowsKey',
	'SET XACT_ABORT, NOCOUNT ON;
	BEGIN TRANSACTION;

	DELETE FROM OrleansRemindersTable
	WHERE
		ServiceId = @ServiceId AND @ServiceId IS NOT NULL
		AND GrainId = @GrainId AND @GrainId IS NOT NULL;

	SELECT @@ROWCOUNT;
	COMMIT TRANSACTION;
	'
WHERE NOT EXISTS
(
	SELECT 1 FROM OrleansQuery oqt
	WHERE oqt.[QueryKey] = 'DeleteReminderRowsKey'
);
