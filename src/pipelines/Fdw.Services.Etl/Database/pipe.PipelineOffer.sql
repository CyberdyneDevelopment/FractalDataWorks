-- FDW-6135 (the pipelines a tenant and a person are offered): a definition a tenant controls about a pipeline, so it is the pipeline's own configuration (pipe), versioned and under the tenant's row-level security, not a fact a run produced.
CREATE TABLE pipe.PipelineOffer
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        -- Why an Id of its own: the configuration save and retire path versions and retires a row by ONE logical key (Id), and what an offer is made of (a pipeline and a person or a role) is not one column.
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        -- Why PipelineId has no foreign key: a pipeline is versioned (its Id repeats across versions), so no key can point at it. The offers of a deleted pipeline are retired by the delete, and are never read before the pipeline itself is found.
        ,PipelineId                 UNIQUEIDENTIFIER   NOT NULL
        ,PersonId                   UNIQUEIDENTIFIER   NULL
        ,RoleName                   NVARCHAR(200)      NULL
        ,TenantId                   UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId          UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_PipelineOffer PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_PipelineOffer_PersonOrRole CHECK (PersonId IS NULL OR RoleName IS NULL)
    );
GO

CREATE UNIQUE INDEX UX_PipelineOffer_Id_Current
    ON pipe.PipelineOffer(Id)
    WHERE IsCurrent = 1;
GO

-- Why the pair and the role: one offer of a pipeline to the whole tenant (both empty), to one person, or to one role, current and not deleted, once. Empty compares equal to empty in a unique index.
CREATE UNIQUE INDEX UX_PipelineOffer_Pipeline_PersonOrRole_Current
    ON pipe.PipelineOffer(PipelineId, PersonId, RoleName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineOffer_PipelineId
    ON pipe.PipelineOffer(PipelineId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineOffer_TenantId
    ON pipe.PipelineOffer(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PipelineOffer_Id
    ON pipe.PipelineOffer(Id);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'FDW-6135: a pipeline offered to the whole tenant (no person and no role), to one person, or to the holders of one role. A start whose pipeline a variable named is allowed only when an offer stands. One row offers one pipeline once; a row states at most one of the person and the role. Written and retired through the configuration save and retire path; no offer, no start.',
    @level0type = N'SCHEMA', @level0name = N'pipe', @level1type = N'TABLE', @level1name = N'PipelineOffer';
GO
