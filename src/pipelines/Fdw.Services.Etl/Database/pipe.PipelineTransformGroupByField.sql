-- Why: FDW-556 — Aggregate transforms need a group-by column list; none existed previously (the JSON
-- blob mechanism this replaces carried GroupByFields inline). One row per group-by field, ordered by
-- Ordinal.
CREATE TABLE pipe.PipelineTransformGroupByField
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,PipelineTransformRowId   INT   NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,FieldName                VARCHAR(256)       NOT NULL
        ,Ordinal                  INT                NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PipelineTransformGroupByField_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformGroupByField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformGroupByField_Id
    ON pipe.PipelineTransformGroupByField(Id);
GO

CREATE INDEX IX_PipelineTransformGroupByField_IsCurrent
    ON pipe.PipelineTransformGroupByField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformGroupByField_IsDeleted
    ON pipe.PipelineTransformGroupByField(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformGroupByField_PipelineTransformRowId
    ON pipe.PipelineTransformGroupByField(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformGroupByField_Id_Current
    ON pipe.PipelineTransformGroupByField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformGroupByField_TenantId
    ON pipe.PipelineTransformGroupByField(TenantId);
GO
