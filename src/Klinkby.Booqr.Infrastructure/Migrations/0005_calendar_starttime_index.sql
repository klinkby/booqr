-- Index for the overview statistics queries (GET /api/statistics/overview).
-- Applied by SchemaMigrator, connected as booqr_migrator, inside one transaction
-- under an advisory lock. Pure DDL; SchemaMigrator records the applied version afterwards.
-- Writes to app.calendar wait while the index is built, so run the migration at a quiet time.
--
-- endtime is kept in the index: without it PostgreSQL prefers idx_calendar_time_range
-- for a large business and reads the calendar of every business in the overview queries.
-- The index is not limited to non-deleted rows because the freed-times and cancellations
-- queries read deleted rows too. idx_calendar_time_range is kept: the reminder job uses
-- it across businesses.

create index idx_calendar_tenant_starttime on app.calendar (tenant_id, starttime, endtime);
