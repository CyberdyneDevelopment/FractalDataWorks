-- FDW-2041: one component of a graph pipeline, of any kind. A pipeline is one list of components (there are no steps and no data flow box): a source, a transformation, a join, a destination, and the actions that were steps (Set variable, Execute SQL, Execute pipeline, Notify) and the loops (For loop, For each, Do while). ParentComponent names the loop whose body the component is in, as a link names its components; NULL is top level. Earlier history (all still true of the columns): FDW-1396 (script columns FDW-1443; Stage (FDW-2040) is the optional number a component runs in: none runs first, then stage 1, and when every component of a stage has finished the next higher one runs; which kinds require a data store and a container is ComponentSettings' to say, not a CHECK's: a run parameter may supply either (pipe.PipelineComponentSettingBinding), and then the column here is NULL, FDW-10373). ComponentType is a ComponentTypes option name. Why one wide row with NULLs and no defaults (the precedent is pipe.PipelineTransform): each column belongs to the kinds the catalogue (ComponentTypes) says take that setting, and the engine refuses a component of a kind that does not state a setting it requires; it never picks one. The former step columns (FDW-1403, folded in by FDW-2041): VariableName (a loop's variable, or the variable Set variable sets), StartValue, EndValue, StepValue (For loop), ListVariable (For each), ConditionExpression and MaxIterations (Do while), ConstantType and ConstantText (Set variable), TargetPipeline, AwaitCompletion, ResultVariable and FailOnChildFailure (Execute pipeline), NotificationRuleName, RunPoint and NotificationMessage (Notify), TransformationName (the transformation a Set variable applies, FDW-2042); DataStoreName and ScriptText are also an Execute SQL component's. List-valued settings are rows of pipe.PipelineComponentField, pipe.PipelineComponentColumn, pipe.PipelineComponentSplitOutput and pipe.PipelineComponentParameter. LayoutX and LayoutY are presentation only: the engine never reads them. The destination options of the old load step, FDW-1636: versioning (EffectiveFromColumn, EffectiveToColumn, CurrentFlagColumn, InsertOnlyRuleColumn and InsertOnlyRuleValue) and soft delete (SoftDeleteMode and its flag, time and marker columns); the column values are the rows of pipe.PipelineComponentValueSource. PhysicalPath and PhysicalName (FDW-1952) override where a container source or destination reads or writes: the declared path and container name give the shape (format, columns), these give the address the connection uses, so a file whose name is known only when the run starts can be read; they need a declared container. TargetKind is the name of a TargetKinds option (Container, File, Files) that says what a ContainerSource reads, and FilesList is the name of the list run parameter that holds the file names of the Files kind (FDW-3089); both NULL for every other component and for a ContainerSource saved before them, which reads one container as it did. A ContainerDestination or DataSetDestination states TargetKind too (FDW-3193): Container or DataSet writes the declared container or the data set's container, File writes one file at PhysicalName (and PhysicalPath, if stated) in place of the declared container's, and Files writes one file for each value of SplitField, the field whose value names the file each row goes to; a DataSetDestination's PhysicalPath and PhysicalName need its data set in place of a container.
CREATE TABLE pipe.PipelineComponent
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId       INT                   NOT NULL
        ,ParentComponent                        VARCHAR(256)           NULL
        ,[Name]                                 VARCHAR(256)           NOT NULL
        ,ComponentType                          VARCHAR(100)           NOT NULL
        ,DataSetName                            VARCHAR(200)           NULL
        ,DataStoreName                          VARCHAR(200)           NULL
        ,PathName                               VARCHAR(200)           NULL
        ,ContainerName                          VARCHAR(200)           NULL
        ,PhysicalPath                           VARCHAR(500)           NULL
        ,PhysicalName                           VARCHAR(500)           NULL
        ,TargetKind                             VARCHAR(50)            NULL
        ,FilesList                              VARCHAR(200)           NULL
        ,SplitField                             VARCHAR(200)           NULL
        ,BatchSize                              INT                    NULL
        ,LoadKind                               VARCHAR(100)           NULL
        ,TruncateFirst                          BIT                    NULL
        ,JoinKind                               VARCHAR(50)            NULL
        ,RightPrefix                            VARCHAR(100)           NULL
        ,Routing                                VARCHAR(50)            NULL
        ,UnmatchedOutput                        VARCHAR(200)           NULL
        ,ErrorOutput                            VARCHAR(200)           NULL
        ,FieldName                              VARCHAR(256)           NULL
        ,TargetName                             VARCHAR(256)           NULL
        ,Delimiter                              VARCHAR(50)            NULL
        ,KeepsEmpty                             BIT                    NULL
        ,ScriptText                             NVARCHAR(MAX)          NULL
        ,MaxRows                                INT                    NULL
        ,Stage                                  INT                    NULL
        ,EffectiveFromColumn                    VARCHAR(200)           NULL
        ,EffectiveToColumn                      VARCHAR(200)           NULL
        ,CurrentFlagColumn                      VARCHAR(200)           NULL
        ,InsertOnlyRuleColumn                   VARCHAR(200)           NULL
        ,InsertOnlyRuleValue                    VARCHAR(200)           NULL
        ,SoftDeleteMode                         VARCHAR(50)            NULL
        ,DeletedFlagColumn                      VARCHAR(200)           NULL
        -- FDW-3823: the value a soft delete writes to DeletedFlagColumn; a soft delete states it, and it has no DEFAULT.
        ,DeletedFlagValue                       BIT                    NULL
        ,DeletedAtColumn                        VARCHAR(200)           NULL
        ,SoftDeleteMarkerColumn                 VARCHAR(200)           NULL
        ,SoftDeleteMarkerValue                  VARCHAR(200)           NULL
        -- FDW-4956: an AbsentFromSource soft delete stages each batch's keys in StageContainer (a container of the destination's data store that declares the key columns
        -- and StageKeyColumn) and sweeps once at the end; SweepRejectedRowsRule (a SweepRejectedRowsRules option, Refuse or Proceed) says what the sweep does when
        -- rows were rejected upstream. All three are required with that mode and refused with the others; none has a DEFAULT.
        ,StageContainer                         VARCHAR(200)           NULL
        ,StageKeyColumn                         VARCHAR(200)           NULL
        ,SweepRejectedRowsRule                  VARCHAR(50)            NULL
        -- FDW-4988: an UnmatchedKeysRules option (Fail or Warn): what an update or delete-by-key destination does with a key that matched no row.
        -- Required with those load kinds and refused with the others; no DEFAULT.
        ,UnmatchedKeysRule                      VARCHAR(50)            NULL
        -- FDW-7275: the settings of the 1.6.0 decision, loop, call, notification and ask kinds, one column each, nullable, no DEFAULT. A setting a kind requires is refused when the graph is saved, not read as a default.
        -- TestOutput: a loop takes the output of a decision inside it as its test, written component.output (FDW-6134).
        ,TestOutput                              VARCHAR(520)           NULL
        -- GateLogic: the logic a Gate combines its lines by (FDW-6134).
        ,GateLogic                               VARCHAR(20)            NULL
        -- OtherwiseFires: whether a Switch fires its otherwise output for a value no outcome names; a Switch states it (FDW-6134).
        ,OtherwiseFires                          BIT                    NULL
        -- Outcomes: the outcomes of a Switch, separated by commas (FDW-6134).
        ,Outcomes                                VARCHAR(2000)          NULL
        -- TargetVariable: the variable an Execute pipeline component reads the name of the pipeline to start from (FDW-6135).
        ,TargetVariable                          VARCHAR(256)           NULL
        -- AllowedTargets: the pipelines an Execute pipeline component may start through TargetVariable, separated by commas (FDW-6135).
        ,AllowedTargets                          VARCHAR(2000)          NULL
        -- OutputMap: the outputs an Execute pipeline component reads into variables, one line each as output=variable (FDW-6136).
        ,OutputMap                               VARCHAR(2000)          NULL
        -- NotificationSubject: the subject a Send component sends with (FDW-6138).
        ,NotificationSubject                     VARCHAR(500)           NULL
        -- NotificationPayloadType: the type of the payload a Send component sends (FDW-6138).
        ,NotificationPayloadType                 VARCHAR(100)           NULL
        -- AskPolicy: the answer policy an Ask component judges its call under (FDW-6142).
        ,AskPolicy                               VARCHAR(256)           NULL
        -- AskCall: the call the answer policy judges (FDW-6142).
        ,AskCall                                 VARCHAR(1000)          NULL
        -- AskKind: the kind of request an Ask component keeps: Question or Choice (FDW-6142).
        ,AskKind                                 VARCHAR(50)            NULL
        -- ContinuationPipeline: the pipeline the answer starts (FDW-6142).
        ,ContinuationPipeline                    VARCHAR(256)           NULL
        -- AnswerParameter: the continuation parameter that receives the answer (FDW-6142).
        ,AnswerParameter                         VARCHAR(256)           NULL
        -- AskTitle: the title an Ask component shows the person (FDW-6142).
        ,AskTitle                                VARCHAR(500)           NULL
        -- AskBody: the body an Ask component shows the person (FDW-6142).
        ,AskBody                                 VARCHAR(4000)          NULL
        -- AskOptions: the options of a choice, one on each line (FDW-6142).
        ,AskOptions                              VARCHAR(2000)          NULL
        -- GrantVariable: the variable that holds the id of the stored grant an Ask component judges against (FDW-6142).
        ,GrantVariable                           VARCHAR(256)           NULL
        ,VariableName                           VARCHAR(256)           NULL
        ,StartValue                             INT                    NULL
        ,EndValue                               INT                    NULL
        ,StepValue                              INT                    NULL
        ,ListVariable                           VARCHAR(256)           NULL
        ,ConditionExpression                    VARCHAR(2000)          NULL
        ,MaxIterations                          INT                    NULL
        ,ConstantType                           VARCHAR(50)            NULL
        ,ConstantText                           VARCHAR(4000)          NULL
        ,TargetPipeline                         VARCHAR(256)           NULL
        ,AwaitCompletion                        BIT                    NULL
        ,ResultVariable                         VARCHAR(256)           NULL
        ,FailOnChildFailure                     BIT                    NULL
        ,NotificationRuleName                   VARCHAR(256)           NULL
        ,RunPoint                               VARCHAR(20)            NULL
        ,NotificationMessage                    VARCHAR(2000)          NULL
        ,TransformationName                     VARCHAR(256)           NULL
        ,LayoutX                                INT                    NULL
        ,LayoutY                                INT                    NULL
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
        -- FDW-5347: a ReadDataOptions step reads the stored data options from OptionsContainer on the data store OptionsDataStore (it is declared last because the migration appends the columns, so a database that is upgraded and one that is created have the same column order; its other settings, DataStoreName, ContainerName, FieldName and ResultVariable, name the column the options are about and the variable the list is kept in); both are required for that kind and refused for the others; neither has a DEFAULT.
        ,OptionsDataStore                       VARCHAR(200)           NULL
        ,OptionsContainer                       VARCHAR(200)           NULL
        -- FDW-6261: the container that holds the values of the rules a ReadDataOptions step reads (FDW-6344); required for that kind and refused for the others; no DEFAULT. Declared last, as OptionsDataStore and OptionsContainer were, so the migration appends it and a database that is upgraded and one that is created have the same column order.
        ,OptionValuesContainer                  VARCHAR(200)           NULL
        -- FDW-10373: the settings of the maintenance steps; each is NULL for a component that does not state it, and none has a DEFAULT. Declared last, so the migration appends them where this file has them.
        ,AllTables                              BIT                    NULL
        ,MaintainedTables                       NVARCHAR(MAX)          NULL
        ,ReorganizePercent                      INT                    NULL
        ,RebuildPercent                         INT                    NULL
        ,MinimumPages                           INT                    NULL
        ,BackupDestination                      NVARCHAR(1000)         NULL
        ,ProcedureName                          NVARCHAR(260)          NULL
        ,DateColumn                             NVARCHAR(128)          NULL
        ,AgeDays                                INT                    NULL
        ,DateTimeZone                           VARCHAR(100)           NULL
        ,TimeoutSeconds                         INT                    NULL
        ,CONSTRAINT FK_PipelineComponent_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT CK_PipelineComponent_TargetKind CHECK
            (
                (TargetKind IS NULL AND FilesList IS NULL AND SplitField IS NULL)
                OR (TargetKind IS NOT NULL AND (
                       (ComponentType = 'ContainerSource' AND SplitField IS NULL AND (
                           (TargetKind = 'Container' AND PhysicalPath IS NULL AND PhysicalName IS NULL AND FilesList IS NULL)
                        OR (TargetKind = 'File' AND PhysicalName IS NOT NULL AND FilesList IS NULL)
                        OR (TargetKind = 'Files' AND FilesList IS NOT NULL AND PhysicalName IS NULL)))
                    OR (ComponentType IN ('ContainerDestination', 'DataSetDestination') AND FilesList IS NULL AND (
                           (TargetKind = 'Container' AND ComponentType = 'ContainerDestination' AND ContainerName IS NOT NULL AND PhysicalPath IS NULL AND PhysicalName IS NULL AND SplitField IS NULL)
                        OR (TargetKind = 'DataSet' AND ComponentType = 'DataSetDestination' AND DataSetName IS NOT NULL AND PhysicalPath IS NULL AND PhysicalName IS NULL AND SplitField IS NULL)
                        OR (TargetKind = 'File' AND PhysicalName IS NOT NULL AND SplitField IS NULL)
                        OR (TargetKind = 'Files' AND SplitField IS NOT NULL AND PhysicalName IS NULL)))))
            )
        ,CONSTRAINT CK_PipelineComponent_BatchSize CHECK (BatchSize IS NULL OR BatchSize >= 1)
        ,CONSTRAINT CK_PipelineComponent_Stage CHECK (Stage IS NULL OR Stage >= 1)
        ,CONSTRAINT PK_PipelineComponent PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineComponent_Id
    ON pipe.PipelineComponent(Id);
GO

CREATE INDEX IX_PipelineComponent_IsCurrent
    ON pipe.PipelineComponent(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineComponent_IsDeleted
    ON pipe.PipelineComponent(IsDeleted);
GO

CREATE INDEX IX_PipelineComponent_GraphPipelineConfigurationRowId
    ON pipe.PipelineComponent(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineComponent_Id_Current
    ON pipe.PipelineComponent(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineComponent_GraphPipelineConfigurationRowId_Name_Current
    ON pipe.PipelineComponent(GraphPipelineConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineComponent_TenantId
    ON pipe.PipelineComponent(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One component of a graph pipeline, of any kind (FDW-2041); its settings are columns here and rows of the component field, column and split-output tables (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineComponent';
GO
