-- Orleans AdoNet Grain Storage for SQLite
-- Run this script to create the storage table

CREATE TABLE IF NOT EXISTS OrleansStorage (
	GrainIdHash INTEGER NOT NULL,
	GrainIdN0 BIGINT NOT NULL,
	GrainIdN1 BIGINT NOT NULL,
	GrainTypeHash INTEGER NOT NULL,
	GrainTypeString NVARCHAR(512) NOT NULL,
	GrainIdExtensionString NVARCHAR(512),
	ServiceId NVARCHAR(150) NOT NULL,
	PayloadBinary BLOB,
	PayloadJson TEXT,
	PayloadXml TEXT,
	ModifiedOn DATETIME NOT NULL,
	Version INTEGER
);

CREATE INDEX IF NOT EXISTS IX_OrleansStorage 
	ON OrleansStorage(GrainIdHash, GrainTypeHash);
