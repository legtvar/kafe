#!/usr/bin/env python3
"""Restore the legacy dump, apply corrections, and export artifact/shard comparison CSVs."""

from __future__ import annotations

import argparse
import csv
import datetime as dt
import json
import os
import pathlib
import shutil
import subprocess
import sys
import time
import uuid
from collections import defaultdict
from typing import Any


ARTIFACT_COLUMNS = [
    "artifact_id",
    "created_at",
    "is_deleted",
    "is_project",
    "old_artifact_name_iv",
    "new_artifact_name_iv",
    "old_artifact_name_cs",
    "new_artifact_name_cs",
    "old_artifact_name_sk",
    "new_artifact_name_sk",
    "old_artifact_name_en",
    "new_artifact_name_en",
    "old_other_langs",
    "new_other_langs",
    "old_project_name_iv",
    "old_project_name_cs",
    "old_project_name_sk",
    "project_groups_iv",
    "playlists_iv",
]
SHARD_COLUMNS = [
    "shard_id",
    "shard_kind",
    "artifact_id",
    "is_generated",
    "is_artifact_deleted",
    "old_name",
    "new_name",
    "old_artifact_name_iv",
    "old_artifact_name_cs",
    "old_artifact_name_sk",
    "new_artifact_name_iv",
    "new_artifact_name_cs",
    "new_artifact_name_sk",
]
SHARD_TABLES = {
    "video": "mt_doc_videoshardinfo",
    "image": "mt_doc_imageshardinfo",
    "subtitles": "mt_doc_subtitlesshardinfo",
    "blend": "mt_doc_blendshardinfo",
    "blob": "mt_doc_blobshardinfo",
}
PAYLOAD_KINDS = {
    "Kafe.Media.MediaInfo": "video",
    "Kafe.Media.ImageInfo": "image",
    "Kafe.Media.SubtitlesInfo": "subtitles",
    "Kafe.Mate.BlendInfo": "blend",
    "Kafe.BlobShard": "blob",
}
REQUIRED_CORRECTIONS = {
    "WmaMigrationInfoCorrection",
    "ProjectArtifactCorrection",
    "VariantShardCorrection",
    "ShardRenameCorrection",
}


def run(command: list[str], **kwargs: Any) -> subprocess.CompletedProcess[str]:
    command = [os.fspath(part) for part in command]
    return subprocess.run(command, check=True, text=True, encoding="utf-8", **kwargs)


def log_tail(path: pathlib.Path, line_count: int = 30) -> str:
    if not path.exists():
        return ""
    lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    return "\n".join(lines[-line_count:])


def run_logged(
    command: list[str],
    log_path: pathlib.Path,
    *,
    env: dict[str, str],
    stdin: Any = None,
) -> None:
    command = [os.fspath(part) for part in command]
    with log_path.open("wb") as log:
        result = subprocess.run(
            command,
            env=env,
            stdin=stdin,
            stdout=log,
            stderr=subprocess.STDOUT,
        )
    if result.returncode != 0:
        raise RuntimeError(
            f"Command failed with exit code {result.returncode}: {' '.join(command)}\n"
            f"Last log lines from {log_path}:\n{log_tail(log_path)}"
        )


class Export:
    def __init__(self, args: argparse.Namespace) -> None:
        self.repo = pathlib.Path(__file__).resolve().parent.parent
        self.dump = args.dump.resolve()
        self.archive = args.archive.resolve()
        self.output_dir = args.output_dir.resolve()
        self.log_dir = self.output_dir / "logs"
        suffix = uuid.uuid4().hex[:12]
        self.container = f"kafe-correction-csv-{suffix}"
        self.api_container = f"{self.container}-api"
        self.network = f"{self.container}-network"
        self.storage_volume = f"{self.container}-storage"
        self.database_volume = f"{self.container}-postgres"
        self.image = f"{self.container}:latest"
        self.database = "kafe"
        self.api_process: subprocess.Popen[str] | None = None
        self.api_log: Any = None
        self.timeout = args.timeout
        self.postgres_image = args.postgres_image
        self.env = os.environ.copy()
        self.env["KAFE_BUILD_ENVIRONMENT"] = "agent"

    def docker(self, *args: str, capture: bool = False) -> str:
        result = run(
            ["docker", "exec", "-i", self.container, *args],
            stdout=subprocess.PIPE if capture else None,
        )
        return result.stdout if capture else ""

    def sql(self, query: str) -> str:
        return self.docker(
            "psql",
            "--username=postgres",
            f"--dbname={self.database}",
            "--set=ON_ERROR_STOP=on",
            "--tuples-only",
            "--no-align",
            f"--command={query}",
            capture=True,
        )

    def json_rows(self, query: str) -> list[dict[str, Any]]:
        output = self.sql(query)
        return [json.loads(line) for line in output.splitlines() if line.strip()]

    def documents(self, table: str) -> list[dict[str, Any]]:
        return self.json_rows(f"SELECT data FROM public.{table} ORDER BY id")

    def start_postgres(self) -> None:
        print(f"Starting disposable PostgreSQL container {self.container}...")
        run(["docker", "network", "create", self.network], stdout=subprocess.DEVNULL)
        run(
            [
                "docker",
                "run",
                "--detach",
                "--rm",
                f"--name={self.container}",
                "--env=POSTGRES_USER=postgres",
                "--env=POSTGRES_PASSWORD=postgres",
                "--env=POSTGRES_DB=postgres",
                f"--network={self.network}",
                "--network-alias=db",
                f"--volume={self.database_volume}:/var/lib/postgresql/data",
                self.postgres_image,
            ],
            stdout=subprocess.DEVNULL,
        )
        deadline = time.monotonic() + 120
        while time.monotonic() < deadline:
            ready = subprocess.run(
                ["docker", "exec", self.container, "pg_isready", "--username=postgres"],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            if ready.returncode == 0:
                break
            time.sleep(1)
        else:
            raise RuntimeError("PostgreSQL did not become ready within 120 seconds")

    def restore(self) -> None:
        print(f"Restoring {self.dump.name}...")
        self.docker("createdb", "--username=postgres", self.database)
        with self.dump.open("rb") as source:
            run_logged(
                [
                    "docker",
                    "exec",
                    "-i",
                    self.container,
                    "psql",
                    "--username=postgres",
                    f"--dbname={self.database}",
                    "--set=ON_ERROR_STOP=on",
                ],
                self.log_dir / "restore.log",
                env=self.env,
                stdin=source,
            )

    def restore_archive(self) -> None:
        print(f"Restoring {self.archive.name} as the archive directory...")
        run_logged(
            [
                "docker",
                "run",
                "--rm",
                "--entrypoint=sh",
                f"--volume={self.storage_volume}:/mnt/kafe",
                f"--volume={self.archive}:/mnt/wma_migrations.tar.gz:ro",
                self.postgres_image,
                "-c",
                "mkdir -p /mnt/kafe/archive && "
                "tar -xzf /mnt/wma_migrations.tar.gz -C /mnt/kafe/archive",
            ],
            self.log_dir / "archive.log",
            env=self.env,
        )

    def api_arguments(self) -> list[str]:
        return [
            f"--network={self.network}",
            "--env=ASPNETCORE_ENVIRONMENT=Development",
            "--env=ConnectionStrings__postgres="
            "Host=db;Port=5432;Database=postgres;Username=postgres;Password=postgres;"
            "Include Error Detail=true",
            "--env=ConnectionStrings__KAFE="
            f"Host=db;Port=5432;Database={self.database};Username=postgres;Password=postgres;"
            "Include Error Detail=true",
            "--env=Storage__SecretsDirectory=/mnt/kafe/secrets",
            "--env=Storage__TempDirectory=/mnt/kafe/temp",
            "--env=Storage__ArchiveDirectory=/mnt/kafe/archive",
            "--env=Storage__GeneratedDirectory=/mnt/kafe/generated",
            "--env=Email__ServiceType=Debug",
            "--env=VideoConversion__IsDry=true",
            "--env=Otlp__Endpoint=http://127.0.0.1:1",
            f"--volume={self.storage_volume}:/mnt/kafe",
        ]

    def build(self) -> None:
        print("Building the API image from a clean Docker context...")
        run_logged(
            [
                "docker",
                "build",
                "--file",
                self.repo / "Scripts" / "export_correction_csvs.Dockerfile",
                "--tag",
                self.image,
                "--build-arg",
                "KAFE_VERSION=0.0.0-correction-export",
                self.repo,
            ],
            self.log_dir / "build.log",
            env=self.env,
        )
        # The rebuilt database needs the space otherwise retained by temporary BuildKit layers.
        run(["docker", "builder", "prune", "--force"], stdout=subprocess.DEVNULL)

    def rebuild_projections(self) -> None:
        print("Rebuilding all Marten projections...")
        run_logged(
            [
                "docker",
                "run",
                "--rm",
                *self.api_arguments(),
                self.image,
                "/app/Kafe.Api",
                "projections",
                "rebuild",
                "--shard-timeout",
                "30m",
            ],
            self.log_dir / "projections.log",
            env=self.env,
        )

    def apply_corrections(self) -> None:
        print("Starting the API to apply corrections...")
        api_log_path = self.log_dir / "api.log"
        self.api_log = api_log_path.open("w", encoding="utf-8")
        self.api_process = subprocess.Popen(
            [
                "docker",
                "run",
                "--rm",
                f"--name={self.api_container}",
                *self.api_arguments(),
                self.image,
            ],
            cwd=self.repo,
            env=self.env,
            stdout=self.api_log,
            stderr=subprocess.STDOUT,
            text=True,
        )
        deadline = time.monotonic() + self.timeout
        while time.monotonic() < deadline:
            applied = {
                line.strip()
                for line in self.sql(
                    "SELECT id FROM public.mt_doc_eventcorrectioninfo"
                ).splitlines()
                if line.strip()
            }
            if REQUIRED_CORRECTIONS <= applied:
                return
            if self.api_process.poll() is not None:
                raise RuntimeError(
                    f"The API exited with code {self.api_process.returncode} while applying corrections.\n"
                    f"Last log lines from {api_log_path}:\n{log_tail(api_log_path)}"
                )
            time.sleep(1)
        raise RuntimeError(
            f"Corrections did not finish within {self.timeout} seconds.\n"
            f"Last log lines from {api_log_path}:\n{log_tail(api_log_path)}"
        )

    def stop_api(self) -> None:
        if self.api_process is not None:
            if self.api_process.poll() is None:
                subprocess.run(
                    ["docker", "stop", "--time", "60", self.api_container],
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                )
                try:
                    self.api_process.wait(timeout=70)
                except subprocess.TimeoutExpired:
                    self.api_process.kill()
                    self.api_process.wait()
            self.api_process = None
        if self.api_log is not None:
            self.api_log.close()
            self.api_log = None

    def cleanup(self) -> None:
        self.stop_api()
        for command in (
            ["docker", "rm", "--force", self.api_container, self.container],
            ["docker", "volume", "rm", "--force", self.storage_volume, self.database_volume],
            ["docker", "network", "rm", self.network],
            ["docker", "image", "rm", "--force", self.image],
        ):
            subprocess.run(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def google_sheets_datetime(value: Any) -> str:
    if not value:
        return ""
    parsed = dt.datetime.fromisoformat(value)
    if parsed.tzinfo is None:
        parsed = parsed.replace(tzinfo=dt.timezone.utc)
    return parsed.astimezone(dt.timezone.utc).strftime("%Y-%m-%d %H:%M:%S")


def localized(value: Any) -> dict[str, str]:
    if isinstance(value, dict) and "Value" in value:
        value = value["Value"]
    return value if isinstance(value, dict) else {}


def language(name: dict[str, str], code: str) -> str:
    value = name.get(code)
    return value if isinstance(value, str) else ""


def other_languages(name: dict[str, str]) -> str:
    return ";".join(sorted(set(name) - {"iv", "cs", "sk"}))


def joined(values: set[str]) -> str:
    return ";".join(sorted(values))


def entry_artifact_id(entry: Any) -> str | None:
    if isinstance(entry, str):
        return entry
    if isinstance(entry, dict):
        value = entry.get("ArtifactId")
        return value if isinstance(value, str) else None
    return None


def add_language_columns(
    row: dict[str, str],
    prefix: str,
    name: dict[str, str],
    codes: tuple[str, ...] = ("iv", "cs", "sk"),
) -> None:
    for code in codes:
        row[f"{prefix}_{code}"] = language(name, code)


def write_csv(path: pathlib.Path, columns: list[str], rows: list[dict[str, str]]) -> None:
    temporary = path.with_suffix(path.suffix + ".tmp")
    with temporary.open("w", encoding="utf-8", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=columns, extrasaction="raise")
        writer.writeheader()
        writer.writerows(rows)
    temporary.replace(path)


def export_csvs(export: Export) -> tuple[int, int]:
    print("Reading legacy documents from the restored dump...")
    old_artifacts = {document["Id"]: document for document in export.documents("mt_doc_artifactinfo")}
    old_projects = {document["Id"]: document for document in export.documents("mt_doc_projectinfo")}
    old_shards: dict[str, dict[str, Any]] = {}
    for kind, table in SHARD_TABLES.items():
        extension = (
            "data->'Info'->>'FileExtension'"
            if kind == "blob"
            else "data->'Variants'->'original'->>'FileExtension'"
        )
        rows = export.json_rows(
            "SELECT jsonb_build_object("
            "'Id', id, 'FileName', data->'FileName', "
            "'UploadFileName', data->'UploadFileName', "
            f"'FileExtension', {extension}, "
            "'ArtifactId', data->>'ArtifactId', "
            f"'Kind', '{kind}') FROM public.{table} ORDER BY id"
        )
        old_shards.update({document["Id"]: document for document in rows})

    artifact_project_ids: dict[str, set[str]] = defaultdict(set)
    for project_id, project in old_projects.items():
        for artifact in project.get("Artifacts") or []:
            if artifact_id := artifact.get("Id"):
                artifact_project_ids[artifact_id].add(project_id)
    for row in export.json_rows(
        "SELECT jsonb_build_object('ProjectId', stream_id, 'ArtifactId', data->>'ArtifactId') "
        "FROM public.mt_events WHERE type = 'project_artifact_added'"
    ):
        if row["ArtifactId"]:
            artifact_project_ids[row["ArtifactId"]].add(row["ProjectId"])

    export.build()
    export.rebuild_projections()
    export.apply_corrections()
    export.stop_api()

    print("Reading corrected documents...")
    new_artifacts = {document["Id"]: document for document in export.documents("mt_doc_artifactinfo")}
    new_projects = {document["Id"]: document for document in export.documents("mt_doc_projectinfo")}
    new_groups = {document["Id"]: document for document in export.documents("mt_doc_projectgroupinfo")}
    new_playlists = export.documents("mt_doc_playlistinfo")
    new_shards = export.documents("mt_doc_shardinfo")
    deleted_artifact_ids = {
        line.strip()
        for line in export.sql(
            "SELECT DISTINCT stream_id FROM public.mt_events WHERE type = 'artifact_deleted'"
        ).splitlines()
        if line.strip()
    }

    artifact_group_names: dict[str, set[str]] = defaultdict(set)
    main_project_artifact_ids = {
        project["ArtifactId"] for project in new_projects.values() if project.get("ArtifactId")
    }
    for project_id, project in new_projects.items():
        if artifact_id := project.get("ArtifactId"):
            artifact_project_ids[artifact_id].add(project_id)
    for artifact_id, project_ids in artifact_project_ids.items():
        for project_id in project_ids:
            project = new_projects.get(project_id) or old_projects.get(project_id)
            if project is None:
                continue
            group = new_groups.get(project.get("ProjectGroupId"))
            group_name = language(localized(group.get("Name")) if group else {}, "iv")
            if group_name:
                artifact_group_names[artifact_id].add(group_name)

    artifact_playlist_names: dict[str, set[str]] = defaultdict(set)
    for playlist in new_playlists:
        playlist_name = language(localized(playlist.get("Name")), "iv")
        if not playlist_name:
            continue
        for entry in playlist.get("EntryIds") or []:
            if artifact_id := entry_artifact_id(entry):
                artifact_playlist_names[artifact_id].add(playlist_name)

    artifact_rows: list[dict[str, str]] = []
    for artifact_id in sorted(new_artifacts):
        old_name = localized(old_artifacts.get(artifact_id, {}).get("Name"))
        new_name = localized(
            new_artifacts[artifact_id].get("Properties", {}).get("Name")
        )
        old_project_names = [
            localized(old_projects[project_id].get("Name"))
            for project_id in artifact_project_ids.get(artifact_id, set())
            if project_id in old_projects
        ]
        row = {
            "artifact_id": artifact_id,
            "created_at": google_sheets_datetime(new_artifacts[artifact_id].get("AddedOn")),
            "is_deleted": "true" if artifact_id in deleted_artifact_ids else "false",
            "is_project": "TRUE" if artifact_id in main_project_artifact_ids else "FALSE",
            "old_other_langs": other_languages(old_name),
            "new_other_langs": other_languages(new_name),
            "project_groups_iv": joined(artifact_group_names.get(artifact_id, set())),
            "playlists_iv": joined(artifact_playlist_names.get(artifact_id, set())),
        }
        add_language_columns(row, "old_artifact_name", old_name, ("iv", "cs", "sk", "en"))
        add_language_columns(row, "new_artifact_name", new_name, ("iv", "cs", "sk", "en"))
        for code in ("iv", "cs", "sk"):
            row[f"old_project_name_{code}"] = joined(
                {language(name, code) for name in old_project_names if language(name, code)}
            )
        artifact_rows.append(row)

    shard_artifact_ids: dict[str, str] = {}
    shard_kinds: dict[str, str] = {}
    for shard in new_shards:
        shard_id = shard["Id"]
        if shard_id in old_shards:
            shard_artifact_ids[shard_id] = old_shards[shard_id]["ArtifactId"]
            shard_kinds[shard_id] = old_shards[shard_id]["Kind"]
            continue
        for link in shard.get("Links") or []:
            source_id = link.get("DestinationId")
            if source_id in old_shards:
                shard_artifact_ids[shard_id] = old_shards[source_id]["ArtifactId"]
                shard_kinds[shard_id] = old_shards[source_id]["Kind"]
                break
        else:
            dotnet_type = shard.get("Payload", {}).get("DotnetType")
            if dotnet_type not in PAYLOAD_KINDS:
                raise RuntimeError(f"Cannot determine shard kind and artifact for '{shard_id}'")
            shard_kinds[shard_id] = PAYLOAD_KINDS[dotnet_type]

    shard_rows: list[dict[str, str]] = []
    for shard in sorted(new_shards, key=lambda item: item["Id"]):
        shard_id = shard["Id"]
        old_shard = old_shards.get(shard_id, {})
        artifact_id = shard_artifact_ids.get(shard_id)
        old_name = localized(
            old_artifacts.get(artifact_id, {}).get("Name") if artifact_id else None
        )
        new_name = localized(
            new_artifacts.get(artifact_id, {}).get("Properties", {}).get("Name")
            if artifact_id
            else None
        )
        old_file_name = old_shard.get("FileName") or old_shard.get("UploadFileName")
        if not old_file_name and old_shard:
            # Legacy creation upcasters use <id><original extension> when no name was stored.
            old_file_name = f"{shard_id}{old_shard.get('FileExtension') or '.blob'}"
        row = {
            "shard_id": shard_id,
            "shard_kind": shard_kinds[shard_id],
            "artifact_id": artifact_id or "",
            "is_generated": "TRUE" if shard_id not in old_shards else "FALSE",
            "is_artifact_deleted": (
                "TRUE" if artifact_id in deleted_artifact_ids else "FALSE"
            ),
            "old_name": old_file_name or "",
            "new_name": shard.get("FileName") or "",
        }
        add_language_columns(row, "old_artifact_name", old_name)
        add_language_columns(row, "new_artifact_name", new_name)
        shard_rows.append(row)

    write_csv(export.output_dir / "artifacts.csv", ARTIFACT_COLUMNS, artifact_rows)
    write_csv(export.output_dir / "shards.csv", SHARD_COLUMNS, shard_rows)
    return len(artifact_rows), len(shard_rows)


def parse_args() -> argparse.Namespace:
    repo = pathlib.Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--dump",
        type=pathlib.Path,
        default=repo / "2026-12-18_kafe_local.sql",
        help="legacy plain SQL dump (default: %(default)s)",
    )
    parser.add_argument(
        "--archive",
        type=pathlib.Path,
        default=repo / "wma_migrations.tar.gz",
        help="archive directory tarball containing WMA migration sidecars (default: %(default)s)",
    )
    parser.add_argument(
        "--output-dir",
        type=pathlib.Path,
        default=repo / "artifacts" / "corrections",
        help="CSV and log output directory (default: %(default)s)",
    )
    parser.add_argument(
        "--postgres-image",
        default="postgres:17-alpine",
        help="disposable PostgreSQL image (default: %(default)s)",
    )
    parser.add_argument(
        "--timeout",
        type=int,
        default=3600,
        help="correction timeout in seconds (default: %(default)s)",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if not args.dump.is_file():
        print(f"Dump not found: {args.dump}", file=sys.stderr)
        return 2
    if not args.archive.is_file():
        print(f"Archive not found: {args.archive}", file=sys.stderr)
        return 2
    if shutil.which("docker") is None:
        print("Required executable not found: docker", file=sys.stderr)
        return 2

    export = Export(args)
    export.log_dir.mkdir(parents=True, exist_ok=True)
    try:
        export.start_postgres()
        export.restore()
        export.restore_archive()
        artifact_count, shard_count = export_csvs(export)
    except Exception as error:
        print(f"Export failed: {error}", file=sys.stderr)
        print(f"Logs: {export.log_dir}", file=sys.stderr)
        return 1
    finally:
        export.cleanup()

    print(f"Wrote {artifact_count} artifacts to {export.output_dir / 'artifacts.csv'}")
    print(f"Wrote {shard_count} shards to {export.output_dir / 'shards.csv'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
