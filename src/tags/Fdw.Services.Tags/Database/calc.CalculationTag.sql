-- A Calculation carries a Tag (FDW-3669): one row per Calculation and tag, holding its own Id (app-minted, as on every platform table) and the two Ids, and nothing else. Tagging inserts a row;
-- removing a tag from a Calculation retires it (IsCurrent = 0, IsDeleted = 1); a link is never changed.
-- CalculationId holds NO foreign key: calc.CalculationEntity's Id is unique only among current rows (UX_CalculationEntity_Id_Current), because the domain record has list
-- fields and is re-versioned on a change, so a foreign key cannot target it. The tag service checks the Calculation exists when it links,
-- and every read starts from the Calculation, so a link to a retired one is never shown.
CREATE TABLE calc.CalculationTag
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,CalculationId      UNIQUEIDENTIFIER   NOT NULL
        ,TagId               UNIQUEIDENTIFIER   NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_CalculationTag PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_CalculationTag_Tag FOREIGN KEY (TagId) REFERENCES tag.Tag(Id)
    );
GO

CREATE UNIQUE INDEX UX_CalculationTag_Id_Current
    ON calc.CalculationTag(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_CalculationTag_IsCurrent
    ON calc.CalculationTag(IsCurrent);
GO

CREATE INDEX IX_CalculationTag_IsDeleted
    ON calc.CalculationTag(IsDeleted);
GO

CREATE INDEX IX_CalculationTag_TagId
    ON calc.CalculationTag(TagId);
GO

CREATE INDEX IX_CalculationTag_TenantId
    ON calc.CalculationTag(TenantId);
GO

-- Why: a Calculation carries a tag at most once.
CREATE UNIQUE INDEX UX_CalculationTag_CalculationId_TagId_Current
    ON calc.CalculationTag(CalculationId, TagId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_CalculationTag_Id
    ON calc.CalculationTag(Id);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The tags a Calculation carries: one row per Calculation and tag, nothing else.',
    @level0type = N'SCHEMA', @level0name = N'calc',
    @level1type = N'TABLE',  @level1name = N'CalculationTag';
GO
