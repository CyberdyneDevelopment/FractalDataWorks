IF OBJECT_ID(N'notify.NotificationRuleConfiguration', N'U') IS NOT NULL
   AND OBJECT_ID(N'pipe.Pipeline', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_NotificationRuleConfiguration_Pipeline' AND parent_object_id = OBJECT_ID(N'notify.NotificationRuleConfiguration'))
    EXEC (N'ALTER TABLE notify.NotificationRuleConfiguration ADD CONSTRAINT FK_NotificationRuleConfiguration_Pipeline FOREIGN KEY (PipelineId) REFERENCES pipe.Pipeline (Id)');
