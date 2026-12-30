-- A data store's working areas (FDW-6394): the names of the paths or schemas whose tables exist only while a pipeline runs, such as a staging schema. One row per name.
-- Lineage, the console map and the script check leave a table in one of these out. Name is as wide as data.DataPath.Name, because it is compared with it.
-- No row means the store has no working area: no DDL default and nothing assumed. The store reads and writes these rows with itself, like data.DataPath.
CREATE TABLE data.DataStoreWorkingPath
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,DataStoreConfigurationRowId      INT   NOT NULL
        ,[Name]              VARCHAR(500)      NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataStoreWorkingPath_DataStoreConfiguration FOREIGN KEY (DataStoreConfigurationRowId) REFERENCES data.DataStoreConfiguration(RowId)
        ,CONSTRAINT PK_DataStoreWorkingPath PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataStoreWorkingPath_DataStoreId
    ON data.DataStoreWorkingPath(DataStoreConfigurationRowId);
GO

CREATE INDEX IX_DataStoreWorkingPath_Id
    ON data.DataStoreWorkingPath(Id);
GO

CREATE INDEX IX_DataStoreWorkingPath_IsCurrent
    ON data.DataStoreWorkingPath(IsCurrent);
GO

CREATE INDEX IX_DataStoreWorkingPath_IsDeleted
    ON data.DataStoreWorkingPath(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataStoreWorkingPath_DataStoreId_Name_Current
    ON data.DataStoreWorkingPath(DataStoreConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataStoreWorkingPath_Id_Current
    ON data.DataStoreWorkingPath(Id)
    WHERE IsCurrent = 1;
GO
