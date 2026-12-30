-- Why: Weighted pick strategy body; its values are the child rows.
CREATE TABLE data.WeightedPickStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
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
        ,CONSTRAINT PK_WeightedPickStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WeightedPickStandIn_Id ON data.WeightedPickStandIn(Id);
GO

CREATE INDEX IX_WeightedPickStandIn_IsCurrent ON data.WeightedPickStandIn(IsCurrent);
GO

CREATE INDEX IX_WeightedPickStandIn_IsDeleted ON data.WeightedPickStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WeightedPickStandIn_Id_Current ON data.WeightedPickStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WeightedPickStandIn_DataSetFieldStandInId ON data.WeightedPickStandIn(DataSetFieldStandInId);
GO
