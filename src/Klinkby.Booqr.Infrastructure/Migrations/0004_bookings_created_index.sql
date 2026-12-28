-- Index for the today-statistics query (GET /api/statistics/today).
-- Applied by SchemaMigrator, connected as booqr_migrator, inside one transaction
-- under an advisory lock. Pure DDL; SchemaMigrator records the applied version afterwards.
-- Writes to app.bookings wait while the index is built, so run the migration at a quiet time.

create index idx_bookings_tenant_created on app.bookings (tenant_id, created);
