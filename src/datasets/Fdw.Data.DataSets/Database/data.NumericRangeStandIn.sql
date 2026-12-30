-- Why: Numeric range strategy body.
CREATE TABLE data.NumericRangeStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,MinValue           DECIMAL(38,10)    NOT NULL
        ,MaxValue           DECIMAL(38,10)    NOT NULL
        ,Decimals           INT                NULL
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
        ,CONSTRAINT PK_NumericRangeStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_NumericRangeStandIn_Id ON data.NumericRangeStandIn(Id);
GO

CREATE INDEX IX_NumericRangeStandIn_IsCurrent ON data.NumericRangeStandIn(IsCurrent);
GO

CREATE INDEX IX_NumericRangeStandIn_IsDeleted ON data.NumericRangeStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_NumericRangeStandIn_Id_Current ON data.NumericRangeStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_NumericRangeStandIn_DataSetFieldStandInId ON data.NumericRangeStandIn(DataSetFieldStandInId);
GO
