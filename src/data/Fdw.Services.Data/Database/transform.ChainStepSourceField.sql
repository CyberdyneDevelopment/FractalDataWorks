CREATE TABLE transform.ChainStepSourceField
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ChainStepId              UNIQUEIDENTIFIER   NOT NULL
        ,ChainStepRowId           INT   NOT NULL
        ,FieldName                VARCHAR(256)      NOT NULL
        ,Ordinal                  INT                NOT NULL DEFAULT 0
        ,TenantId                 UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId        UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ChainStepSourceField_ChainStep FOREIGN KEY (ChainStepRowId) REFERENCES transform.ChainStep(RowId)
        ,CONSTRAINT PK_ChainStepSourceField PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by ChainStepRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ChainStepSourceField_ChainStepRowId
    ON transform.ChainStepSourceField(ChainStepRowId);
GO

CREATE INDEX IX_ChainStepSourceField_Id
    ON transform.ChainStepSourceField(Id);
GO

CREATE INDEX IX_ChainStepSourceField_IsCurrent
    ON transform.ChainStepSourceField(IsCurrent);
GO

CREATE INDEX IX_ChainStepSourceField_IsDeleted
    ON transform.ChainStepSourceField(IsDeleted);
GO

CREATE INDEX IX_ChainStepSourceField_ChainStepId
    ON transform.ChainStepSourceField(ChainStepId);
GO

CREATE UNIQUE INDEX UX_ChainStepSourceField_Id_Current
    ON transform.ChainStepSourceField(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ChainStepSourceField_ChainStepId_Ordinal_Current
    ON transform.ChainStepSourceField(ChainStepId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ChainStepSourceField_TenantId
    ON transform.ChainStepSourceField(TenantId);
GO
