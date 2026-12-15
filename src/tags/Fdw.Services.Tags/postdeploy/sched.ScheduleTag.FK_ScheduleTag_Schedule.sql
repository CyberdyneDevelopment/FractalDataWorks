IF OBJECT_ID(N'sched.ScheduleTag', N'U') IS NOT NULL
   AND OBJECT_ID(N'sched.Schedule', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ScheduleTag_Schedule' AND parent_object_id = OBJECT_ID(N'sched.ScheduleTag'))
    EXEC (N'ALTER TABLE sched.ScheduleTag ADD CONSTRAINT FK_ScheduleTag_Schedule FOREIGN KEY (ScheduleId) REFERENCES sched.Schedule (Id)');
