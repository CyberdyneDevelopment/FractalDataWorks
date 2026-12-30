CREATE TABLE transform.FieldTransformationConfiguration
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,TransformationRowId      INT                NOT NULL
        -- Why a name and not a key: the operation is a TransformationTypes option (Trim, Replace,
        -- ...), which lives in code, not in a table.
        ,TransformationType       VARCHAR(100)       NOT NULL
        -- Why here and not on the domain row: a domain row carries identity only. System-provided
        -- transformations are seeded, owned by the global tenant, and not edited by tenants; a
        -- custom one is a tenant's own row of the same kind.
        ,IsSystemProvided         BIT                NOT NULL DEFAULT 0
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_FieldTransformationConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_FieldTransformationConfiguration_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by TransformationRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_FieldTransformationConfiguration_TransformationRowId
    ON transform.FieldTransformationConfiguration(TransformationRowId);
GO

CREATE UNIQUE INDEX UX_FieldTransformationConfiguration_TransformationRowId_Current
    ON transform.FieldTransformationConfiguration(TransformationRowId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_FieldTransformationConfiguration_TenantId
    ON transform.FieldTransformationConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Field implementation of a Transformation: one per-field operation (a TransformationTypes option) and, in FieldTransformationConfigurationParameter, the values of its parameters. IsSystemProvided marks the seeded standard ones.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'FieldTransformationConfiguration';
GO
