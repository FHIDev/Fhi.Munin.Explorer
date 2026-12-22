#!/usr/bin/env python3
"""Held-out check of who runs beside the release's write token and secrets (Fhi.Metadata-l9l2n.244).

Usage: python3 scripts/test_release_workflow_heldout.py
"""

import re
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
RELEASE = yaml.safe_load((ROOT / ".github" / "workflows" / "release.yml").read_text(encoding="utf-8"))
JOBS = RELEASE["jobs"]
OWN_COMMIT = {"${{ github.workflow_sha }}", "${{ github.sha }}"}
USED_OUTPUT = re.compile(r"needs\.([\w-]+)\.outputs\.(?:sha|version)\b")
RUNS_REPO_CODE = re.compile(
    r"(?:^|[;&|(]\s*|\b(?:then|do|else)\s+)"
    r"(?:\./|(?:bash|sh|pwsh|python3?)\s+(?:-\S+\s+)*\S*(?:/|\.sh\b|\.ps1\b|\.py\b)|dotnet\b|npm\b|node\b)"
)
SWITCHES = re.compile(r"\bgit\s+(?:-\S+\s+)*(?:checkout|switch)\b")


def has_write(job):
    # A job with no permissions of its own inherits the workflow's.
    perms = job.get("permissions", RELEASE.get("permissions"))
    if perms == "write-all":
        return True
    return isinstance(perms, dict) and "write" in perms.values()


def privileged(job):
    return "environment" in job or has_write(job)


def commands(step):
    for line in step.get("run", "").splitlines():
        line = line.strip()
        if line and not line.startswith("#"):
            yield line


def checkouts(job):
    return [s for s in job.get("steps", []) if str(s.get("uses", "")).startswith("actions/checkout")]


def used_outputs():
    return sorted(set(USED_OUTPUT.findall(yaml.safe_dump(RELEASE))))


class WhatRunsBesideTheToken(unittest.TestCase):
    def test_the_checks_found_something_to_look_at(self):
        self.assertTrue([n for n, j in JOBS.items() if privileged(j)], "no job with an environment or a write permission")
        self.assertTrue(used_outputs(), "no needs.<job>.outputs.sha or .version is used")

    def test_a_job_with_secrets_or_write_checks_out_only_its_own_commit(self):
        bad = []
        for name, job in JOBS.items():
            if not privileged(job):
                continue
            for step in checkouts(job):
                ref = str(step.get("with", {}).get("ref", "")).strip()
                if ref not in OWN_COMMIT:
                    bad.append(f"job '{name}' checks out ref {ref or '(none)'}")
            for step in job.get("steps", []):
                for line in commands(step):
                    if SWITCHES.search(line):
                        bad.append(f"job '{name}' runs '{line}'")
        self.assertEqual([], bad, "must check out github.workflow_sha only: " + "; ".join(bad))

    def test_the_commit_and_version_come_from_a_job_that_runs_no_repository_code(self):
        bad = []
        for name in sorted(set(used_outputs())):
            job = JOBS.get(name)
            if job is None:
                bad.append(f"job '{name}' does not exist")
                continue
            if privileged(job):
                bad.append(f"job '{name}' has an environment or a write permission")
            for step in job.get("steps", []):
                if str(step.get("uses", "")).startswith("./"):
                    bad.append(f"job '{name}' uses local action {step['uses']}")
                for line in commands(step):
                    if RUNS_REPO_CODE.search(line):
                        bad.append(f"job '{name}' runs '{line}'")
        self.assertEqual([], bad, "sha and version must come from a job with no repository code: " + "; ".join(bad))


if __name__ == "__main__":
    unittest.main()
