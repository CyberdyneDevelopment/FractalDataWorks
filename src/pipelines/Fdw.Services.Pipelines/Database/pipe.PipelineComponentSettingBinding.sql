-- FDW-1722. A single-value setting of a component (SettingName, as the component catalogue names it) that takes its value from a run parameter of the pipeline (ParameterName) instead of holding one. The run converts the parameter to the setting's type; a bound setting holds no value of its own.
CREATE TABLE pipe.PipelineComponentSettingBinding
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineComponentRowId                            INT                    NOT NULL
        ,SettingName                            VARCHAR(100)           NOT NULL
        ,ParameterName                          VARCHAR(256)           NOT NULL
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
        ,CONSTRAINT FK_PipelineComponentSettingBinding_PipelineComponent FOREIGN KEY (PipelineComponentRowId) REFERENCES pipe.PipelineComponent(RowId)
        ,CONSTRAINT PK_PipelineComponentSettingBinding PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponentSettingBinding_Id
    ON pipe.PipelineComponentSettingBinding(Id);
GO

CREATE INDEX IX_PipelineComponentSettingBinding_IsCurrent
    ON pipe.PipelineComponentSettingBinding(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponentSettingBinding_IsDeleted
    ON pipe.PipelineComponentSettingBinding(IsDeleted);
GO

CREATE INDEX IX_PipelineComponentSettingBinding_PipelineComponentRowId
    ON pipe.PipelineComponentSettingBinding(PipelineComponentRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponentSettingBinding_Id_Current
    ON pipe.PipelineComponentSettingBinding(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponentSettingBinding_Setting_Current
    ON pipe.PipelineComponentSettingBinding(PipelineComponentRowId, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponentSettingBinding_TenantId
    ON pipe.PipelineComponentSettingBinding(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A setting of a component that takes its value from a run parameter instead of holding one (FDW-1722).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponentSettingBinding';
GO
