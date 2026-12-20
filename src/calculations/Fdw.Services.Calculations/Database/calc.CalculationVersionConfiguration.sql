-- The CalculationVersion implementation: what a version of a calculation carries beyond the fields its list shows. A version says only its
-- description, which lives on calc.CalculationVersion, so this row holds nothing of its own yet; it is reached only through its domain row --
-- CalculationVersionRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE calc.CalculationVersionConfiguration
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,Id                        UNIQUEIDENTIFIER   NOT NULL
        ,CalculationVersionRowId   INT                NOT NULL
        ,TenantId                  UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_CalculationVersionConfiguration_CalculationVersion FOREIGN KEY (CalculationVersionRowId) REFERENCES calc.CalculationVersion(RowId)
        ,CONSTRAINT PK_CalculationVersionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_CalculationVersionConfiguration_Id
    ON calc.CalculationVersionConfiguration(Id);
GO

CREATE INDEX IX_CalculationVersionConfiguration_IsCurrent
    ON calc.CalculationVersionConfiguration(IsCurrent);
GO

CREATE INDEX IX_CalculationVersionConfiguration_IsDeleted
    ON calc.CalculationVersionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_CalculationVersionConfiguration_CalculationVersionRowId_Current
    ON calc.CalculationVersionConfiguration(CalculationVersionRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_CalculationVersionConfiguration_TenantId
    ON calc.CalculationVersionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by CalculationVersionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_CalculationVersionConfiguration_CalculationVersionRowId
    ON calc.CalculationVersionConfiguration(CalculationVersionRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The CalculationVersion configuration.',
    @level0type = N'SCHEMA', @level0name = N'calc',
    @level1type = N'TABLE',  @level1name = N'CalculationVersionConfiguration';
GO
