#!/usr/bin/env bash
set -euo pipefail

# Configuration uses standard PostgreSQL environment variables. For example:
#   PGPASSWORD=postgres PGDATABASE=kafe_naming_actual Scripts/export_legacy_artifacts.sh
export PGHOST="${PGHOST:-localhost}"
export PGPORT="${PGPORT:-5432}"
export PGDATABASE="${PGDATABASE:-kafe_next}"
export PGUSER="${PGUSER:-postgres}"
export PGPASSWORD="${PGUSER:-postgres}"

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
output_file="${1:-${repo_root}/artifacts/legacy_artifacts.csv}"
mkdir -p -- "$(dirname -- "${output_file}")"
temporary_file="$(mktemp "${output_file}.tmp.XXXXXX")"
trap 'rm -f -- "${temporary_file}"' EXIT

psql --set=ON_ERROR_STOP=on > "${temporary_file}" <<'SQL'
COPY (
    WITH project_group_names AS (
        SELECT
            event.data->>'ArtifactId' AS artifact_id,
            string_agg(
                DISTINCT project_group.data->'Name'->>'iv',
                '; ' ORDER BY project_group.data->'Name'->>'iv'
            ) AS names
        FROM public.mt_events AS event
        JOIN public.mt_doc_projectinfo AS project
            ON project.id = event.stream_id
        JOIN public.mt_doc_projectgroupinfo AS project_group
            ON project_group.id = project.data->>'ProjectGroupId'
        WHERE event.type = 'project_artifact_added'
            AND project_group.data->'Name'->>'iv' IS NOT NULL
        GROUP BY event.data->>'ArtifactId'
    ),
    playlist_names AS (
        SELECT
            entry.value->>'ArtifactId' AS artifact_id,
            string_agg(
                DISTINCT playlist.data->'Name'->>'iv',
                '; ' ORDER BY playlist.data->'Name'->>'iv'
            ) AS names
        FROM public.mt_doc_playlistinfo AS playlist
        CROSS JOIN LATERAL jsonb_array_elements(playlist.data->'EntryIds') AS entry(value)
        WHERE playlist.data->'Name'->>'iv' IS NOT NULL
        GROUP BY entry.value->>'ArtifactId'
    )
    SELECT
        artifact.id,
        artifact.data->'Properties'->'Name'->'Value'->>'iv' AS artifact_name,
        artifact.data->'Properties'->'Name'->'Value'->>'en' AS artifact_name_en,
        artifact.data->'Properties'->'Name'->'Value'->>'cs' AS artifact_name_cs,
        artifact.data->'Properties'->'Name'->'Value'->>'sk' AS artifact_name_sk,
        coalesce(project_group_names.names, '') AS project_group_name,
        coalesce(playlist_names.names, '') AS playlist_name,
        artifact.data->>'IsArchived' AS is_archived,
        coalesce(artifact.data->>'SuccessorArtifactId', '') AS successor_artifact_id
    FROM public.mt_doc_artifactinfo AS artifact
    LEFT JOIN project_group_names
        ON project_group_names.artifact_id = artifact.id
    LEFT JOIN playlist_names
        ON playlist_names.artifact_id = artifact.id
    ORDER BY artifact.id
) TO STDOUT WITH (FORMAT csv, HEADER true, ENCODING 'UTF8');
SQL

mv -- "${temporary_file}" "${output_file}"
trap - EXIT
printf 'Wrote %s\n' "${output_file}"
