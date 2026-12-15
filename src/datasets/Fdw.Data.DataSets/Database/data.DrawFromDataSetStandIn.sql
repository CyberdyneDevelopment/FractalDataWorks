-- Why: Draws values from another set, so a foreign key looks like one.
CREATE TABLE data.DrawFromDataSetStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,SourceDataSetId    UNIQUEIDENTIFIER   NOT NULL
        ,SourceFieldId      UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_DrawFromDataSetStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DrawFromDataSetStandIn_Id ON data.DrawFromDataSetStandIn(Id);
GO

CREATE INDEX IX_DrawFromDataSetStandIn_IsCurrent ON data.DrawFromDataSetStandIn(IsCurrent);
GO

CREATE INDEX IX_DrawFromDataSetStandIn_IsDeleted ON data.DrawFromDataSetStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DrawFromDataSetStandIn_Id_Current ON data.DrawFromDataSetStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DrawFromDataSetStandIn_DataSetFieldStandInId ON data.DrawFromDataSetStandIn(DataSetFieldStandInId);
GO
