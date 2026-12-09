#!/usr/bin/env bash
# Run version-specific tests against disposable databases on the CI runner.
set -euo pipefail

results="$1"
container=""
cleanup() {
  if [[ -n "$container" ]]; then
    docker rm -f -v "$container" >/dev/null
    container=""
  fi
}
trap cleanup EXIT

wait_for_query() {
  for attempt in {1..60}; do
    if timeout 5s docker exec "$container" "$@" >/dev/null 2>&1; then
      return
    fi
    sleep 1
  done
  docker logs --tail 50 "$container" >&2
  return 1
}

for major in 18 19; do
  options=()
  if [[ "$major" == 19 ]]; then
    options=(-c shared_preload_libraries=pg_stash_advice -c compute_query_id=on -c pg_stash_advice.persist=off)
  fi
  container="$(docker run --detach --publish 127.0.0.1::5432 \
    -e POSTGRES_PASSWORD=nextorm-ci -e POSTGRES_DB=nextorm "postgres:$major" "${options[@]}")"
  psql_args=(psql -h 127.0.0.1 -U postgres -d nextorm -XAt -v ON_ERROR_STOP=1)
  wait_for_query env PGPASSWORD=nextorm-ci "${psql_args[@]}" -c 'SELECT 1'
  version="$(docker exec -e PGPASSWORD=nextorm-ci "$container" "${psql_args[@]}" -c 'SHOW server_version_num')"
  [[ "$version" =~ ^[0-9]+$ && "$((version / 10000))" == "$major" ]]

  if [[ "$major" == 19 ]]; then
    docker exec -e PGPASSWORD=nextorm-ci "$container" "${psql_args[@]}" -c 'CREATE EXTENSION pg_stash_advice'
    export NEXTORM_C05_PLAN_ADVICE_MODULE=pg_plan_advice NEXTORM_C05_STASH_TEST_INSTANCE=1
  fi
  address="$(docker port "$container" 5432/tcp)"
  NEXTORM_POSTGRES_CONNECTION="Host=127.0.0.1;Port=${address##*:};Database=nextorm;Username=postgres;Password=nextorm-ci" \
    python3 tools/integration/update_test_summary.py "$results" --run-version "pg$major"
  cleanup
done

container="$(docker run --detach --publish 127.0.0.1::8123 --memory 2g \
  -e CLICKHOUSE_USER=nextorm -e CLICKHOUSE_PASSWORD=nextorm-ci -e CLICKHOUSE_DB=nextorm \
  clickhouse/clickhouse-server:25.9-alpine)"
clickhouse_args=(clickhouse-client --user nextorm --password nextorm-ci --database nextorm)
wait_for_query "${clickhouse_args[@]}" --query 'SELECT 1'
version="$(docker exec "$container" "${clickhouse_args[@]}" --query 'SELECT version()')"
[[ "$version" == 25.9.* ]]
address="$(docker port "$container" 8123/tcp)"
NEXTORM_CLICKHOUSE_CONNECTION="Host=127.0.0.1;Port=${address##*:};Database=nextorm;Username=nextorm;Password=nextorm-ci" \
  python3 tools/integration/update_test_summary.py "$results" --run-version ch25.9
