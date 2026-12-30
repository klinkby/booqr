-- Index for the overview statistics queries (GET /api/statistics/overview).
-- Applied by SchemaMigrator, connected as booqr_migrator, inside one transaction
-- under an advisory lock. Pure DDL; SchemaMigrator records the applied version afterwards.
-- Keep endtime in the index: without it PostgreSQL prefers idx_calendar_time_range
-- for a large business and reads the calendar of every business in queries 1, 2, 4 and 5.
-- Do not limit it to non-deleted rows, because widgets 5 and 6 read deleted ones.
-- Writes to calendar wait while the index is built, so run the migration at a quiet time.

create index idx_calendar_tenant_starttime on app.calendar (tenant_id, starttime, endtime);
