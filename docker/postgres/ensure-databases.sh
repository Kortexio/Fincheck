#!/bin/sh
set -eu

HOST="${POSTGRES_HOST:-postgres}"
PORT="${POSTGRES_PORT:-5432}"
ADMIN_DB="${POSTGRES_ADMIN_DB:-postgres}"
ADMIN_USER="${POSTGRES_ADMIN_USER:-network}"
ADMIN_PASSWORD="${POSTGRES_ADMIN_PASSWORD:-network_dev_change_me}"

export PGPASSWORD="$ADMIN_PASSWORD"
PSQL="psql -h $HOST -p $PORT -U $ADMIN_USER -d $ADMIN_DB -v ON_ERROR_STOP=1"

echo "Waiting for Postgres at $HOST:$PORT..."
until $PSQL -c 'SELECT 1' >/dev/null 2>&1; do
  sleep 2
done

ensure_role() {
  role="$1"
  pass="$2"
  exists=$($PSQL -tAc "SELECT 1 FROM pg_roles WHERE rolname='$role'")
  if [ "$exists" != "1" ]; then
    echo "Creating role $role"
    $PSQL -c "CREATE USER $role WITH PASSWORD '$pass';"
  else
    echo "Role $role already exists"
  fi
}

ensure_db() {
  db="$1"
  owner="$2"
  exists=$($PSQL -tAc "SELECT 1 FROM pg_database WHERE datname='$db'")
  if [ "$exists" != "1" ]; then
    echo "Creating database $db"
    $PSQL -c "CREATE DATABASE $db OWNER $owner;"
  else
    echo "Database $db already exists"
  fi
}

ensure_role fincheck "${FINCHECK_DB_PASSWORD:-fincheck_dev}"
ensure_db fincheck fincheck
ensure_role keycloak "${KEYCLOAK_DB_PASSWORD:-keycloak_dev}"
ensure_db keycloak keycloak

echo "Database bootstrap complete."
