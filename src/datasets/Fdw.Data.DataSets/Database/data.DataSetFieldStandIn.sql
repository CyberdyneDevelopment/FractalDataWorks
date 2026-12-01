-- Why this exists: a sketched field must be able to answer a query. The generated values are NEVER
-- stored — only the recipe and the seed are, so two people looking at the same workspace see the
-- same stand-ins and a saved chart keeps its shape. Materialising the rows would build a
-- fake-data warehouse with its own staleness problem.
CREATE TABLE data.DataSetFieldStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldId     UNIQUEIDENTIFIER   NOT NULL
        -- No CHECK: StandInStrategies is an extensible TypeCollection, validated in the provider.
        ,NullPercent        DECIMAL(5,2)      NULL
        -- Why nullable: null inherits the workspace's seed. A per-field seed is the exception.
        ,Seed               VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_DataSetFieldStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataSetFieldStandIn_Id ON data.DataSetFieldStandIn(Id);
GO

CREATE INDEX IX_DataSetFieldStandIn_IsCurrent ON data.DataSetFieldStandIn(IsCurrent);
GO

CREATE INDEX IX_DataSetFieldStandIn_IsDeleted ON data.DataSetFieldStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetFieldStandIn_Id_Current ON data.DataSetFieldStandIn(Id) WHERE IsCurrent = 1;
GO

-- Why: one stand-in per field. Two recipes for one column has no meaning.
CREATE UNIQUE INDEX UX_DataSetFieldStandIn_Field_Current
    ON data.DataSetFieldStandIn(DataSetFieldId) WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
