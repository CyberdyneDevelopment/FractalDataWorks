CREATE TABLE transform.LookupTransformationConfiguration
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,TransformationRowId      INT                NOT NULL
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
        ,CONSTRAINT PK_LookupTransformationConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_LookupTransformationConfiguration_Transformation FOREIGN KEY (TransformationRowId) REFERENCES transform.Transformation(RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by TransformationRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_LookupTransformationConfiguration_TransformationRowId
    ON transform.LookupTransformationConfiguration(TransformationRowId);
GO

CREATE UNIQUE INDEX UX_LookupTransformationConfiguration_TransformationRowId_Current
    ON transform.LookupTransformationConfiguration(TransformationRowId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_LookupTransformationConfiguration_TenantId
    ON transform.LookupTransformationConfiguration(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Lookup implementation of a Transformation: joins its input to its lookup input on the keys in LookupTransformationConfigurationLookup. The lookup data is whatever the pipeline binds to the lookup port. Ports: input, lookup -> output.',
    @level0type = N'SCHEMA', @level0name = N'transform',
    @level1type = N'TABLE',  @level1name = N'LookupTransformationConfiguration';
GO
