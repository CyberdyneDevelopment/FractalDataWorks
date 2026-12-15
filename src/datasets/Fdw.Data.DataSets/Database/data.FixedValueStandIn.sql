-- Why: Fixed value strategy body.
CREATE TABLE data.FixedValueStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,FixedValue         VARCHAR(MAX)      NOT NULL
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
        ,CONSTRAINT PK_FixedValueStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_FixedValueStandIn_Id ON data.FixedValueStandIn(Id);
GO

CREATE INDEX IX_FixedValueStandIn_IsCurrent ON data.FixedValueStandIn(IsCurrent);
GO

CREATE INDEX IX_FixedValueStandIn_IsDeleted ON data.FixedValueStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_FixedValueStandIn_Id_Current ON data.FixedValueStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_FixedValueStandIn_DataSetFieldStandInId ON data.FixedValueStandIn(DataSetFieldStandInId);
GO
