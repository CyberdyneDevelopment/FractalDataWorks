IF OBJECT_ID(N'sched.ScheduleEvaluation', N'U') IS NOT NULL
   AND OBJECT_ID(N'sched.Schedule', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ScheduleEvaluation_Schedule' AND parent_object_id = OBJECT_ID(N'sched.ScheduleEvaluation'))
    EXEC (N'ALTER TABLE sched.ScheduleEvaluation ADD CONSTRAINT FK_ScheduleEvaluation_Schedule FOREIGN KEY (SubjectId) REFERENCES sched.Schedule (Id)');
