#!/usr/bin/env bash
set -euo pipefail

# Configuration uses standard PostgreSQL environment variables. For example:
#   PGPASSWORD=postgres PGDATABASE=kafe_naming_actual Scripts/export_legacy_shards.sh
export PGHOST="${PGHOST:-localhost}"
export PGPORT="${PGPORT:-5432}"
export PGDATABASE="${PGDATABASE:-kafe_next}"
export PGUSER="${PGUSER:-postgres}"
export PGUSER="${PGUSER:-postgres}"

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
output_file="${1:-${repo_root}/artifacts/legacy_shards.csv}"
mkdir -p -- "$(dirname -- "${output_file}")"
temporary_file="$(mktemp "${output_file}.tmp.XXXXXX")"
trap 'rm -f -- "${temporary_file}"' EXIT

psql --set=ON_ERROR_STOP=on > "${temporary_file}" <<'SQL'
COPY (
    SELECT
        shard.id,
        shard.data->>'FileName' AS shard_name,
        coalesce(creation.artifact_id, '') AS artifact_id,
        shard.data->>'CreatedAt' AS created_at,
        coalesce(shard.data->>'MimeType', '') AS mime_type
    FROM public.mt_doc_shardinfo AS shard
    LEFT JOIN LATERAL (
        SELECT event.data->>'ArtifactId' AS artifact_id
        FROM public.mt_events AS event
        WHERE event.stream_id = shard.id
            AND event.type IN (
                'video_shard_created',
                'image_shard_created',
                'subtitles_shard_created',
                'blend_shard_created',
                'blob_shard_created'
            )
        ORDER BY event.seq_id
        LIMIT 1
    ) AS creation ON true
    ORDER BY shard.id
) TO STDOUT WITH (FORMAT csv, HEADER true, ENCODING 'UTF8');
SQL

mv -- "${temporary_file}" "${output_file}"
trap - EXIT
printf 'Wrote %s\n' "${output_file}"
