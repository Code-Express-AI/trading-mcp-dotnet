/* =====================================================================
   04_added_tables.sql - tables added after the first release

   Every new table goes here, never in 01_schema.sql, so an existing database gets it without a rebuild:
   `docker compose run --rm db-init` runs this file and 03_procedures.sql again on a database that already exists.
   So everything here must be safe to run twice: create a table only if it's missing, and add its row-level security
   predicate only if it isn't there yet. For example:

   IF OBJECT_ID(N'trading.Example') IS NULL
   BEGIN
       CREATE TABLE trading.Example (...);
   END

   IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE target_object_id = OBJECT_ID(N'trading.Example'))
       ALTER SECURITY POLICY trading.CallerClientFilter
           ADD FILTER PREDICATE trading.fn_CallerCanSeeClient(ClientId) ON trading.Example;

   with a line holding only GO after each of the two parts.

   Procedures reading these tables go in 03_procedures.sql, which runs before this file. That works: SQL Server
   only looks for a procedure's tables when it first runs.
   ===================================================================== */
