IF OBJECT_ID(N'workflow.AlertPolicyConfiguration', N'U') IS NOT NULL
   AND OBJECT_ID(N'sched.Schedule', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AlertPolicyConfiguration_Schedule' AND parent_object_id = OBJECT_ID(N'workflow.AlertPolicyConfiguration'))
    EXEC (N'ALTER TABLE workflow.AlertPolicyConfiguration ADD CONSTRAINT FK_AlertPolicyConfiguration_Schedule FOREIGN KEY (ScheduleId) REFERENCES sched.Schedule (Id)');
