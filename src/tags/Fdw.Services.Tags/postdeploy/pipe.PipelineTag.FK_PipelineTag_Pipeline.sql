IF OBJECT_ID(N'pipe.PipelineTag', N'U') IS NOT NULL
   AND OBJECT_ID(N'pipe.Pipeline', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_PipelineTag_Pipeline' AND parent_object_id = OBJECT_ID(N'pipe.PipelineTag'))
    EXEC (N'ALTER TABLE pipe.PipelineTag ADD CONSTRAINT FK_PipelineTag_Pipeline FOREIGN KEY (PipelineId) REFERENCES pipe.Pipeline (Id)');
