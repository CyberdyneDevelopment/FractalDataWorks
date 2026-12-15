-- Why: Sequence strategy body.
CREATE TABLE data.SequenceStandIn
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,DataSetFieldStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,StartValue         BIGINT             NOT NULL
        ,Increment          BIGINT             NOT NULL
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
        ,CONSTRAINT PK_SequenceStandIn PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SequenceStandIn_Id ON data.SequenceStandIn(Id);
GO

CREATE INDEX IX_SequenceStandIn_IsCurrent ON data.SequenceStandIn(IsCurrent);
GO

CREATE INDEX IX_SequenceStandIn_IsDeleted ON data.SequenceStandIn(IsDeleted);
GO

CREATE UNIQUE INDEX UX_SequenceStandIn_Id_Current ON data.SequenceStandIn(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SequenceStandIn_DataSetFieldStandInId ON data.SequenceStandIn(DataSetFieldStandInId);
GO
