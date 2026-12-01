-- Why: One weighted option within a weighted pick.
CREATE TABLE data.WeightedPickStandInValue
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
        ,WeightedPickStandInId            UNIQUEIDENTIFIER   NOT NULL
        ,[Value]            VARCHAR(400)      NOT NULL
        ,Weight             INT                NOT NULL
        ,Ordinal            INT                NOT NULL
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
        ,CONSTRAINT PK_WeightedPickStandInValue PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WeightedPickStandInValue_Id ON data.WeightedPickStandInValue(Id);
GO

CREATE INDEX IX_WeightedPickStandInValue_IsCurrent ON data.WeightedPickStandInValue(IsCurrent);
GO

CREATE INDEX IX_WeightedPickStandInValue_IsDeleted ON data.WeightedPickStandInValue(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WeightedPickStandInValue_Id_Current ON data.WeightedPickStandInValue(Id) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WeightedPickStandInValue_WeightedPickStandInId ON data.WeightedPickStandInValue(WeightedPickStandInId);
GO
