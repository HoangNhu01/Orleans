-- ============================================================
-- Orleans Database Initialization Script for SQL Server
-- ============================================================
-- This script creates all required tables and stored procedures
-- for Orleans Clustering, Grain Storage, and Reminders
-- Run this on a fresh database: OrleansDB
-- ============================================================

USE [Orleans];
GO

-- Drop existing objects (use with caution in production!)
-- DROP TABLE IF EXISTS OrleansMembershipTable;
-- DROP TABLE IF EXISTS OrleansStorage;
-- DROP TABLE IF EXISTS OrleansRemindersTable;
-- DROP TABLE IF EXISTS OrleansQueryResults;
-- GO

-- ============================================================
-- Membership Table (for clustering)
-- ============================================================
CREATE TABLE OrleansMembershipTable
(
    DeploymentId NVARCHAR(150) NOT NULL,
    Address      NVARCHAR(64)  NOT NULL,
    Port         INT           NOT NULL,
    Generation   INT           NOT NULL,
    SiloName     NVARCHAR(150) NOT NULL,
    HostName     NVARCHAR(150) NOT NULL,
    Role         NVARCHAR(150) NULL,
    IAmAliveTime DATETIME2     NOT NULL,
    StartTime    DATETIME2     NOT NULL,
    Version      NVARCHAR(20)  NOT NULL,
    LastUpdateTime DATETIME    NOT NULL DEFAULT (GETDATE()),

    PRIMARY KEY (DeploymentId, Address, Port, Generation)
);

CREATE INDEX IX_OrleansMembershipTable_DeploymentId ON OrleansMembershipTable(DeploymentId);
CREATE INDEX IX_OrleansMembershipTable_IAmAliveTime ON OrleansMembershipTable(IAmAliveTime);
GO

-- ============================================================
-- Storage Table (for Grain state)
-- ============================================================
CREATE TABLE OrleansStorage
(
    grainId       NVARCHAR(150) NOT NULL,
    grainType     NVARCHAR(150) NOT NULL,
    grainStateEtag INT          NOT NULL,
    payload       VARBINARY(MAX) NOT NULL,
    version       BIGINT        NOT NULL DEFAULT 0,
    insertedOn    DATETIME      NOT NULL DEFAULT (GETDATE()),
    modifiedOn    DATETIME      NOT NULL DEFAULT (GETDATE()),

    PRIMARY KEY (grainId, grainType)
);

CREATE INDEX IX_OrleansStorage_GrainType ON OrleansStorage(grainType);
GO

-- ============================================================
-- Reminders Table
-- ============================================================
CREATE TABLE OrleansRemindersTable
(
    ServiceId    NVARCHAR(150) NOT NULL,
    GrainId      NVARCHAR(150) NOT NULL,
    ReminderName NVARCHAR(150) NOT NULL,
    StartTime    DATETIME      NOT NULL,
    Period       INT           NOT NULL,
    GrainHash    INT           NOT NULL,
    Version      BIGINT        NOT NULL DEFAULT 0,

    PRIMARY KEY (ServiceId, GrainId, ReminderName)
);

CREATE INDEX IX_OrleansRemindersTable_StartTime ON OrleansRemindersTable(StartTime);
GO

-- ============================================================
-- Query Table (for Orleans ADO.NET query definitions)
-- ============================================================
CREATE TABLE OrleansQuery
(
    QueryKey VARCHAR(64) NOT NULL,
    QueryText VARCHAR(8000) NOT NULL,
    CONSTRAINT OrleansQuery_Key PRIMARY KEY (QueryKey)
);
GO

-- ============================================================
-- Query Results Table (for distributed queries)
-- ============================================================
CREATE TABLE OrleansQueryResults
(
    Id        UNIQUEIDENTIFIER NOT NULL,
    QueryId   UNIQUEIDENTIFIER NOT NULL,
    ResultXml NVARCHAR(MAX)    NOT NULL,
    CreatedAt DATETIME         NOT NULL DEFAULT (GETDATE()),

    PRIMARY KEY (Id)
);

CREATE INDEX IX_OrleansQueryResults_QueryId ON OrleansQueryResults(QueryId);
CREATE INDEX IX_OrleansQueryResults_CreatedAt ON OrleansQueryResults(CreatedAt);
GO
