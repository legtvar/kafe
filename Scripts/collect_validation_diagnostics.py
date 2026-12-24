#!/usr/bin/env python3
"""Collect the raw project-validation response for every project visible to an admin."""

from __future__ import annotations

import argparse
import concurrent.futures
import datetime as dt
import http.cookiejar
import json
import pathlib
import re
import ssl
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from typing import Any


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(
        self,
        req: urllib.request.Request,
        fp: Any,
        code: int,
        msg: str,
        headers: Any,
        newurl: str,
    ) -> None:
        return None


class ApiClient:
    def __init__(self, base_url: str, timeout: float, insecure: bool) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout = timeout
        self.cookies = http.cookiejar.CookieJar()
        context = ssl._create_unverified_context() if insecure else ssl.create_default_context()
        self.opener = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(self.cookies),
            urllib.request.HTTPSHandler(context=context),
            NoRedirect(),
        )
        self.cookie_lock = threading.Lock()

    def request(
        self,
        path: str,
        *,
        method: str = "GET",
        payload: Any = None,
        allow_redirect: bool = False,
    ) -> tuple[int, dict[str, str], Any]:
        body = None
        headers = {"Accept": "application/json"}
        if payload is not None:
            body = json.dumps(payload).encode("utf-8")
            headers["Content-Type"] = "application/json"
        request = urllib.request.Request(
            f"{self.base_url}{path}", data=body, headers=headers, method=method
        )
        try:
            with self.opener.open(request, timeout=self.timeout) as response:
                raw = response.read().decode("utf-8")
                return response.status, dict(response.headers), parse_json(raw)
        except urllib.error.HTTPError as error:
            raw = error.read().decode("utf-8")
            if allow_redirect and error.code in (301, 302, 303, 307, 308):
                return error.code, dict(error.headers), parse_json(raw)
            return error.code, dict(error.headers), parse_json(raw)


def parse_json(raw: str) -> Any:
    if not raw.strip():
        return None
    try:
        return json.loads(raw)
    except json.JSONDecodeError:
        return {"nonJsonBody": raw}


def wait_for_api(client: ApiClient, timeout: float) -> None:
    deadline = time.monotonic() + timeout
    last_error: Exception | None = None
    while time.monotonic() < deadline:
        try:
            status, _, _ = client.request("/api/v1/projects")
            if status in (200, 401, 403):
                return
        except (OSError, urllib.error.URLError) as error:
            last_error = error
        time.sleep(1)
    raise RuntimeError(f"API did not become ready within {timeout:g}s: {last_error}")


def sign_in(client: ApiClient, email: str, log_path: pathlib.Path) -> None:
    log_offset = log_path.stat().st_size if log_path.exists() else 0
    status, _, response = client.request(
        "/api/v1/tmp-account",
        method="POST",
        payload={"emailAddress": email, "preferredCulture": "iv"},
    )
    if status != 200:
        raise RuntimeError(f"Could not issue a login ticket ({status}): {response}")

    token_pattern = re.compile(r"/account/token/([^\s\"']+)")
    deadline = time.monotonic() + client.timeout
    token = None
    while time.monotonic() < deadline and token is None:
        with log_path.open("r", encoding="utf-8", errors="replace") as log:
            log.seek(log_offset)
            matches = token_pattern.findall(log.read())
        if matches:
            token = matches[-1].rstrip(").,;")
            break
        time.sleep(0.2)
    if token is None:
        raise RuntimeError(f"No confirmation token appeared in {log_path}")

    status, _, response = client.request(
        f"/api/v1/tmp-account/{urllib.parse.quote(token, safe='')}",
        allow_redirect=True,
    )
    if status not in (200, 301, 302, 303, 307, 308):
        raise RuntimeError(f"Could not confirm the login ticket ({status}): {response}")
    if not client.cookies:
        raise RuntimeError("The API did not return an authentication cookie")


def collect_project(client: ApiClient, project: dict[str, Any]) -> dict[str, Any]:
    project_id = project.get("id") or project.get("Id")
    result: dict[str, Any] = {
        "projectId": project_id,
        "projectGroupId": project.get("projectGroupId") or project.get("ProjectGroupId"),
        "name": project.get("name") or project.get("Name"),
        "project": project,
    }
    try:
        status, headers, response = client.request(f"/api/v1/project-validation/{project_id}")
        result["httpStatus"] = status
        result["response"] = response
        if status == 200 and isinstance(response, dict):
            result["diagnostics"] = response.get("diagnostics") or response.get("Diagnostics") or []
        else:
            result["diagnostics"] = None
            result["error"] = f"Validation request returned HTTP {status}"
    except Exception as error:  # Preserve every per-project failure in the output.
        result["httpStatus"] = None
        result["response"] = None
        result["diagnostics"] = None
        result["error"] = f"{type(error).__name__}: {error}"
    return result


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-url", default="http://127.0.0.1:18080")
    parser.add_argument("--output", type=pathlib.Path, required=True)
    parser.add_argument("--api-log", type=pathlib.Path, required=True)
    parser.add_argument("--email", default="kafe@example.com")
    parser.add_argument("--revision", required=True)
    parser.add_argument("--workers", type=int, default=8)
    parser.add_argument("--request-timeout", type=float, default=120)
    parser.add_argument("--ready-timeout", type=float, default=300)
    parser.add_argument("--insecure", action="store_true")
    args = parser.parse_args()

    client = ApiClient(args.base_url, args.request_timeout, args.insecure)
    wait_for_api(client, args.ready_timeout)
    sign_in(client, args.email, args.api_log)
    status, _, projects = client.request("/api/v1/projects")
    if status != 200 or not isinstance(projects, list):
        raise RuntimeError(f"Could not list projects ({status}): {projects}")
    projects.sort(key=lambda project: project.get("id") or project.get("Id"))

    results: list[dict[str, Any]] = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as executor:
        futures = {executor.submit(collect_project, client, project): project for project in projects}
        for completed, future in enumerate(concurrent.futures.as_completed(futures), start=1):
            project = futures[future]
            try:
                results.append(future.result())
            except Exception as error:
                results.append({
                    "projectId": project.get("id") or project.get("Id"),
                    "project": project,
                    "diagnostics": None,
                    "error": f"{type(error).__name__}: {error}",
                })
            if completed % 25 == 0 or completed == len(projects):
                print(f"Collected {completed}/{len(projects)} projects", flush=True)

    results.sort(key=lambda result: result["projectId"])
    diagnostics = [d for result in results for d in (result["diagnostics"] or [])]
    document = {
        "schemaVersion": 1,
        "revision": args.revision,
        "baseUrl": args.base_url,
        "collectedAt": dt.datetime.now(dt.timezone.utc).isoformat(),
        "projectCount": len(results),
        "diagnosticCount": len(diagnostics),
        "failedProjectCount": sum(result["diagnostics"] is None for result in results),
        "projects": results,
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    temporary = args.output.with_suffix(args.output.suffix + ".tmp")
    temporary.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    temporary.replace(args.output)
    print(
        f"Wrote {args.output}: {len(results)} projects, {len(diagnostics)} diagnostics, "
        f"{document['failedProjectCount']} failed projects",
        flush=True,
    )
    return 1 if document["failedProjectCount"] else 0


if __name__ == "__main__":
    sys.exit(main())
