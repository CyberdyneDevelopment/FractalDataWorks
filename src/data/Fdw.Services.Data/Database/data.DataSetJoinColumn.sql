-- The column pairs a join of a Compound or Federated data set matches (FDW-6808), a child of data.DataSetJoin: every pair of a join must match. A join type
-- that matches columns has at least one row here and a Cross join none; the data set's save and read rules keep that, as a CHECK cannot span two tables.
-- LeftFieldName is a logical field of the join's left source and RightFieldName one of its right source. Ordinal has no default: the application states it.
CREATE TABLE data.DataSetJoinColumn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,DataSetJoinRowId   INT                NOT NULL
        ,LeftFieldName      VARCHAR(200)       NOT NULL
        ,RightFieldName     VARCHAR(200)       NOT NULL
        ,Ordinal            INT                NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetJoinColumn_DataSetJoin FOREIGN KEY (DataSetJoinRowId) REFERENCES data.DataSetJoin(RowId)
        ,CONSTRAINT PK_DataSetJoinColumn PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by DataSetJoinRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetJoinColumn_DataSetJoinRowId
    ON data.DataSetJoinColumn(DataSetJoinRowId);
GO

CREATE INDEX IX_DataSetJoinColumn_Id
    ON data.DataSetJoinColumn(Id);
GO

CREATE INDEX IX_DataSetJoinColumn_IsCurrent
    ON data.DataSetJoinColumn(IsCurrent);
GO

CREATE INDEX IX_DataSetJoinColumn_IsDeleted
    ON data.DataSetJoinColumn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetJoinColumn_DataSetJoinRowId_Ordinal_Current
    ON data.DataSetJoinColumn(DataSetJoinRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataSetJoinColumn_Id_Current
    ON data.DataSetJoinColumn(Id)
    WHERE IsCurrent = 1;
GO

-- Extended properties live beside the table so that they deploy with it.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The column pairs a data set join matches (FDW-6808): every pair of a join must match. A join of every row with every row (Cross) has none.', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surrogate primary key (DB-minted identity)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'RowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Logical identity of the column pair, minted by the application (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to data.DataSetJoin (physical row): the join the pair belongs to', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'DataSetJoinRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Logical field name on the join''s left source', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'LeftFieldName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Logical field name on the join''s right source', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'RightFieldName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Position of the pair within its join', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'Ordinal';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Tenant that owns the row', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'TenantId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Visibility group that narrows who reads the row', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'VisibilityGroupId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetJoinColumn', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
