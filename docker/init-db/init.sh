#!/bin/bash
set -e

echo "=== [RideLite] Initializing PostgreSQL Databases ==="

# Create databases
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<-EOSQL
    CREATE DATABASE ridelite_trip;
    CREATE DATABASE ridelite_matching_pricing;
    CREATE DATABASE ridelite_payment;
EOSQL

echo "=== [RideLite] Applying Schemas ==="

# 1. Trip Service
echo "Applying Trip schema to ridelite_trip..."
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "ridelite_trip" -f /opt/ridelite/schema/01-trip.sql

# 2. Matching & Pricing Service
echo "Applying Matching & Pricing schema to ridelite_matching_pricing..."
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "ridelite_matching_pricing" -f /opt/ridelite/schema/02-matching.sql

# 3. Payment Service
echo "Applying Payment schema to ridelite_payment..."
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "ridelite_payment" -f /opt/ridelite/schema/03-payment.sql

bash /opt/ridelite/postgres/configure-roles.sh

echo "=== [RideLite] Database initialization completed successfully! ==="

