CREATE TABLE rsl.PrimaryBackupResiliency
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ResiliencyPolicyRowId    INT   NOT NULL
        -- Why: BackupDataSetId references the data.DataSet.Id that serves as the fallback source.
        ,BackupDataSetId          UNIQUEIDENTIFIER   NOT NULL
        -- Why: RefreshScheduleId references the sched.Schedule.Id used to re-sync primary after recovery.
        ,RefreshScheduleId        UNIQUEIDENTIFIER   NOT NULL
        -- Why: When true, data served from backup is annotated in the lineage graph.
        ,FlagBackupDataInLineage  BIT                NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PrimaryBackupResiliency_ResiliencyPolicy FOREIGN KEY (ResiliencyPolicyRowId) REFERENCES rsl.ResiliencyPolicy(RowId)
        ,CONSTRAINT PK_PrimaryBackupResiliency PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PrimaryBackupResiliency_Id
    ON rsl.PrimaryBackupResiliency(Id);
GO

CREATE INDEX IX_PrimaryBackupResiliency_ResiliencyPolicyRowId
    ON rsl.PrimaryBackupResiliency(ResiliencyPolicyRowId);
GO

CREATE INDEX IX_PrimaryBackupResiliency_IsCurrent
    ON rsl.PrimaryBackupResiliency(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_PrimaryBackupResiliency_Id_Current
    ON rsl.PrimaryBackupResiliency(Id)
    WHERE IsCurrent = 1;
GO
