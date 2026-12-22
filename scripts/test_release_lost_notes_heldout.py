#!/usr/bin/env python3
"""Held-out check: a release whose fragments a later version took must be refused before anything is published.

Runs the real check-job steps and the build-job steps before «Restore» against a staged git history.
Usage: timeout 170 python3 scripts/test_release_lost_notes_heldout.py
"""

import os
import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
JOBS = yaml.safe_load((ROOT / ".github" / "workflows" / "release.yml").read_text(encoding="utf-8"))["jobs"]
V1, V2 = "1.0.0", "1.1.0"
STAND_IN = "#!/usr/bin/env pwsh\nexit 0\n"  # the real floors script needs project files and an earlier tag


def run(cmd, cwd, check=True, env=None):
    done = subprocess.run(cmd, cwd=cwd, env=env, capture_output=True, text=True)
    if check and done.returncode != 0:
        raise AssertionError(f"{cmd} failed:\n{done.stdout}\n{done.stderr}")
    return done


def fragment(category, text):
    return f"category: {category}\n- {text}\n"


class Sandbox:
    def __init__(self, base: Path):
        self.base = base
        self.origin = base / "origin.git"
        self.dev = base / "dev"
        run(["git", "init", "-q", "--bare", "-b", "main", str(self.origin)], base)
        run(["git", "clone", "-q", str(self.origin), str(self.dev)], base)
        self.env = {**os.environ, "GIT_TERMINAL_PROMPT": "0", "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@example.com",
                    "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@example.com"}
        self.env.pop("GITHUB_OUTPUT", None)
        self.git("checkout", "-q", "-b", "main")
        (self.dev / "scripts").mkdir()
        for name in ("release-changelog.sh", "assemble-changelog.ps1"):
            shutil.copy(ROOT / "scripts" / name, self.dev / "scripts" / name)
        (self.dev / "scripts" / "dependency-floors.ps1").write_text(STAND_IN)
        (self.dev / "scripts" / "release-changelog.sh").chmod(0o755)
        marker = "<!-- assemble-changelog: new version sections are inserted directly below this line, newest first. -->"
        (self.dev / "CHANGELOG.md").write_text(f"# Changelog\n\n{marker}\n\n## 0.0.1 — 2026-01-01\n\n### Added\n\n- Old.\n")
        (self.dev / "changelog.d").mkdir()
        (self.dev / "changelog.d" / "README.md").write_text("fragments\n")
        self.commit("start")

    def git(self, *args, check=True):
        return run(["git", *args], self.dev, check, self.env)

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)
        self.git("push", "-q", "origin", "main")

    def add_fragment(self, name, category, text):
        (self.dev / "changelog.d" / name).write_text(fragment(category, text))

    def tag(self, name):
        self.git("tag", name)
        self.git("push", "-q", "origin", name)

    def release_and_merge(self, version, tag):
        # What a successful release leaves: the section on main, the fragments gone, the branch cleaned up.
        self.git("fetch", "-q", "origin")
        run(["./scripts/release-changelog.sh", version, "--tag-sha", tag, "--base", "origin/main"], self.dev, True, self.env)
        self.git("merge", "-q", "--ff-only", f"changelog/v{version}")
        self.git("push", "-q", "origin", "main")
        self.git("push", "-q", "origin", f":refs/heads/changelog/v{version}")
        self.git("branch", "-q", "-D", f"changelog/v{version}")


def resolve(text, tag, job_outputs, step_outputs):
    def one(match):
        parts = match.group(1).strip().split(".")
        if parts == ["inputs", "tag"]:
            return tag
        if parts[0] == "needs" and parts[2] == "outputs":
            return job_outputs.get(parts[1], {}).get(parts[3], "")
        if parts[0] == "steps" and parts[2] == "outputs":
            return step_outputs.get(parts[1], {}).get(parts[3], "")
        if parts == ["github", "run_attempt"]:
            return "1"
        return ""
    return re.sub(r"\$\{\{(.*?)\}\}", one, str(text))


def run_steps(steps, cwd, tag, job_outputs, scratch: Path, job_name):
    """Returns (step_outputs, number of the first failing step or None)."""
    step_outputs = {}
    out = scratch / f"{job_name}-output"
    out.write_text("")
    runner = scratch / f"{job_name}-runner"
    runner.mkdir(exist_ok=True)
    for number, step in enumerate(steps):
        if "run" not in step:
            continue
        # CI sets GITHUB_* and RUNNER_* of its own, and those are another run's.
        inherited = {k: v for k, v in os.environ.items() if not k.startswith(("GITHUB_", "RUNNER_"))}
        env = {**inherited, "GIT_TERMINAL_PROMPT": "0", "GITHUB_RUN_ATTEMPT": "1", "GITHUB_REF": "refs/heads/main", "GITHUB_OUTPUT": str(out),
               "GITHUB_STEP_SUMMARY": str(scratch / "summary"), "RUNNER_TEMP": str(runner), "GITHUB_WORKSPACE": str(cwd),
               "GITHUB_REPOSITORY": "FHIDev/Fhi.Munin.Explorer", "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@example.com"}
        for key, value in (step.get("env") or {}).items():
            env[key] = resolve(value, tag, job_outputs, step_outputs)
        out.write_text("")
        script = scratch / f"{job_name}-{number}.sh"
        script.write_text(step["run"])
        done = subprocess.run(["bash", "--noprofile", "--norc", "-e", str(script)], cwd=cwd, env=env, capture_output=True, text=True)
        written = {}
        for line in out.read_text().splitlines():
            if "=" in line:
                key, _, value = line.partition("=")
                written[key] = value
        if step.get("id"):
            step_outputs[step["id"]] = written
        if done.returncode != 0:
            return step_outputs, number
    return step_outputs, None


def attempt(sandbox: Sandbox, tag: str):
    """The release of one tag as far as the build job's steps before «Restore». Returns the failing step or None."""
    scratch = Path(tempfile.mkdtemp(dir=sandbox.base))
    check = scratch / "check-checkout"
    run(["git", "clone", "-q", str(sandbox.origin), str(check)], sandbox.base)
    steps, failed = run_steps(JOBS["check"]["steps"], check, tag, {}, scratch, "check")
    if failed is not None:
        return ("check", failed)
    outputs = {"check": {key: resolve(value, tag, {}, steps) for key, value in (JOBS["check"].get("outputs") or {}).items()}}

    build_steps = JOBS["build"]["steps"]
    names = [step.get("name") for step in build_steps]
    if "Restore" not in names:
        raise AssertionError("the build job has no «Restore» step, so there is no point to stop at")
    build = scratch / "build-checkout"
    run(["git", "clone", "-q", str(sandbox.origin), str(build)], sandbox.base)
    run(["git", "checkout", "-q", "--detach", outputs["check"]["sha"]], build)
    _, failed = run_steps(build_steps[: names.index("Restore")], build, tag, outputs, scratch, "build")
    return None if failed is None else ("build", failed)


class ReleaseWhoseFragmentsAnotherVersionTook(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.box = Sandbox(Path(self.tmp.name))

    def stage_v1_then_v2_released(self):
        self.box.add_fragment("a.md", "Added", "Alpha.")
        self.box.add_fragment("b.md", "Fixed", "Beta.")
        self.box.commit("v1 content")
        self.box.tag(f"v{V1}")
        self.box.add_fragment("c.md", "Added", "Gamma.")
        self.box.commit("v2 content")
        self.box.tag(f"v{V2}")
        # Tag v1's run failed in the build job, so no changelog/v1 branch was ever pushed.
        self.box.release_and_merge(V2, f"v{V2}")

    def test_a_rerun_of_v1_with_notes_that_are_empty_is_refused(self):
        self.stage_v1_then_v2_released()
        self.assertIsNotNone(attempt(self.box, f"v{V1}"))

    def test_a_rerun_of_v1_with_a_file_name_a_later_change_reused_is_refused(self):
        self.stage_v1_then_v2_released()
        self.box.add_fragment("a.md", "Fixed", "A different change entirely.")
        self.box.commit("later pull request")
        self.assertIsNotNone(attempt(self.box, f"v{V1}"))

    def test_an_ordinary_release_with_its_fragments_still_on_main_passes(self):
        self.box.add_fragment("a.md", "Added", "Alpha.")
        self.box.commit("v1 content")
        self.box.tag(f"v{V1}")
        self.assertIsNone(attempt(self.box, f"v{V1}"))

    def test_running_a_tag_again_when_its_own_section_is_on_main_passes(self):
        self.box.add_fragment("a.md", "Added", "Alpha.")
        self.box.commit("v1 content")
        self.box.tag(f"v{V1}")
        self.box.release_and_merge(V1, f"v{V1}")
        self.assertIsNone(attempt(self.box, f"v{V1}"))


if __name__ == "__main__":
    unittest.main()
