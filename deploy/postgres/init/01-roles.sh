#!/bin/sh
# Runs once, when the postgres container starts on an EMPTY data volume.
# Changing roles later is a manual psql step; see docs/deploy/D2-compose-api-postgres.md.
#
#   vaultbudget_owner - owns the public schema; the migrate job connects as this role
#   vaultbudget_app   - the API's role: data reads and writes only, no DDL
#
# Passwords go in as psql variables on stdin, not on a command line, so they never show up in ps.
set -eu

psql -v ON_ERROR_STOP=1 \
     --username "$POSTGRES_USER" \
     --dbname "$POSTGRES_DB" \
     --set db="$POSTGRES_DB" \
     --set owner_pw="$VAULTBUDGET_OWNER_PASSWORD" \
     --set app_pw="$VAULTBUDGET_APP_PASSWORD" <<'SQL'
CREATE ROLE vaultbudget_owner LOGIN PASSWORD :'owner_pw';
CREATE ROLE vaultbudget_app LOGIN PASSWORD :'app_pw';

REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT, TEMPORARY ON DATABASE :"db" TO vaultbudget_owner, vaultbudget_app;

ALTER SCHEMA public OWNER TO vaultbudget_owner;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO vaultbudget_app;

-- Every table and sequence the owner creates from now on is usable by the app role.
ALTER DEFAULT PRIVILEGES FOR ROLE vaultbudget_owner IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO vaultbudget_app;
ALTER DEFAULT PRIVILEGES FOR ROLE vaultbudget_owner IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO vaultbudget_app;
SQL
