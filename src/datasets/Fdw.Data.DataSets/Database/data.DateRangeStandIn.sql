-- Why: Date range strategy body.
CREATE TABLE data.DateRangeStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,FromDate           DATE               NOT NULL
        ,ToDate             DATE               NOT NULL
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
        ,CONSTRAINT PK_DateRangeStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DateRangeStandIn_Id ON data.DateRangeStandIn(Id);
GO

CREATE INDEX IX_DateRangeStandIn_IsCurrent ON data.DateRangeStandIn(IsCurrent);
GO

CREATE INDEX IX_DateRangeStandIn_IsDeleted ON data.DateRangeStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DateRangeStandIn_Id_Current ON data.DateRangeStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DateRangeStandIn_DataSetFieldStandInId ON data.DateRangeStandIn(DataSetFieldStandInId);
GO
