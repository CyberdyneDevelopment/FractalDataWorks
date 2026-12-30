-- Why this table (FDW-988): the DatumTypes type collection (Fdw.Schema.Abstractions) defines what a
-- column's data is -- an identifier, a category, a date, a measure, metadata, a physical key. This table
-- holds one row per type, keyed by the type's own type-option Id -- the FNV-1a hash of its fully
-- qualified type name, a non-negative 32-bit int -- so every DatumTypeId column refers to a row that
-- exists. Rows come from databases-seed 47-seed-datum-types.sql; renaming or moving a type's class
-- changes its Id and its row. The behavior (which filters it takes, whether it is returned by default)
-- lives on the option in code; this table names the types so the columns can refer to them.
-- No Description column (FDW-6879): each row's description is its type option's own, declared in code; the column was a copy nothing read.
CREATE TABLE data.DatumType
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 INT                NOT NULL
        ,Name               VARCHAR(100)      NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_DatumType PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DatumType_Id
    ON data.DatumType(Id);
GO

CREATE UNIQUE INDEX UX_DatumType_Id_Current
    ON data.DatumType(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why global uniqueness on Name: a type is one of the collection's options, and the option name is
-- what code resolves by. Two current rows with one name would make that resolution ambiguous.
CREATE UNIQUE INDEX UX_DatumType_Name_Current
    ON data.DatumType([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_DatumType_TenantId
    ON data.DatumType(TenantId);
GO
