-- FDW-6133. One setting a component type declares and no column of pipe.PipelineComponent holds (a component type from another package states its own): its value as invariant text. A setting read when the step runs may name variables in it as {{Name}}.
CREATE TABLE pipe.PipelineComponentSetting
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                 INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,ValueText                              VARCHAR(4000)          NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PipelineComponentSetting_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT PK_PipelineComponentSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentSetting_Id
    ON pipe.PipelineComponentSetting(Id);
GO

CREATE INDEX IX_PipelineComponentSetting_IsCurrent
    ON pipe.PipelineComponentSetting(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentSetting_IsDeleted
    ON pipe.PipelineComponentSetting(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentSetting_PipelineComponentRowId
    ON pipe.PipelineComponentSetting(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentSetting_Id_Current
    ON pipe.PipelineComponentSetting(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentSetting_PipelineComponentRowId_SettingName_Current
    ON pipe.PipelineComponentSetting(PipelineComponentRowId, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentSetting_TenantId
    ON pipe.PipelineComponentSetting(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One declared setting of a component that no column of the component holds: its value as invariant text (FDW-6133).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentSetting';
GO
