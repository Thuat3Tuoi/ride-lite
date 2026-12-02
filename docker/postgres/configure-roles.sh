#!/usr/bin/env bash
set -euo pipefail

: "${TRIP_DB_PASSWORD:?Set TRIP_DB_PASSWORD}"
: "${MATCHING_DB_PASSWORD:?Set MATCHING_DB_PASSWORD}"
: "${PAYMENT_DB_PASSWORD:?Set PAYMENT_DB_PASSWORD}"

export PGPASSWORD="${PGPASSWORD:-${POSTGRES_PASSWORD:-}}"
if [[ "$TRIP_DB_PASSWORD" == "$MATCHING_DB_PASSWORD" ||
      "$TRIP_DB_PASSWORD" == "$PAYMENT_DB_PASSWORD" ||
      "$MATCHING_DB_PASSWORD" == "$PAYMENT_DB_PASSWORD" ||
      "$TRIP_DB_PASSWORD" == "$PGPASSWORD" ||
      "$MATCHING_DB_PASSWORD" == "$PGPASSWORD" ||
      "$PAYMENT_DB_PASSWORD" == "$PGPASSWORD" ]]; then
    echo 'Set a distinct password for each database account.' >&2
    exit 1
fi

configure_role() {
    local database="$1" role="$2"
    RIDELITE_RUNTIME_PASSWORD="$3" psql -Xqw -v ON_ERROR_STOP=1 \
        --username "${POSTGRES_USER:-postgres}" --dbname "$database" \
        -v db="$database" -v role="$role" <<'SQL'
\getenv runtime_password RIDELITE_RUNTIME_PASSWORD
BEGIN;
SET LOCAL password_encryption = 'scram-sha-256';

SELECT format('CREATE ROLE %I NOLOGIN', :'role')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'role')
\gexec

ALTER ROLE :"role" WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS PASSWORD :'runtime_password';
REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"db" TO :"role";
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO :"role";

SELECT format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.%I TO %I', table_info.relname, :'role')
FROM pg_class AS table_info
JOIN pg_namespace AS schema_info ON schema_info.oid = table_info.relnamespace
WHERE schema_info.nspname = 'public'
  AND table_info.relkind IN ('r', 'p')
  AND table_info.relname <> '__EFMigrationsHistory'
  AND NOT EXISTS (
    SELECT FROM pg_depend
    WHERE classid = 'pg_class'::regclass AND objid = table_info.oid AND deptype = 'e'
  )
\gexec

GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO :"role";
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"role";
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE ON SEQUENCES TO :"role";

SELECT format('REVOKE ALL ON TABLE public.%I FROM %I', '__EFMigrationsHistory', :'role')
WHERE to_regclass('public."__EFMigrationsHistory"') IS NOT NULL
\gexec

COMMIT;
SQL
    printf 'Configured %s for %s\n' "$role" "$database"
}

configure_role ridelite_trip ridelite_trip_app "$TRIP_DB_PASSWORD"
configure_role ridelite_matching_pricing ridelite_matching_pricing_app "$MATCHING_DB_PASSWORD"
configure_role ridelite_payment ridelite_payment_app "$PAYMENT_DB_PASSWORD"
