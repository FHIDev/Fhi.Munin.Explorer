#!/usr/bin/env python3
"""The release can't be rehearsed before it is on main, so this runs the steps that refuse, and holds who gets the token.

Usage: python3 scripts/test_release_workflow.py
"""

import hashlib
import os
import stat
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
WORKFLOWS = ROOT / ".github" / "workflows"
RELEASE = yaml.safe_load((WORKFLOWS / "release.yml").read_text(encoding="utf-8"))
STARTER = yaml.safe_load((WORKFLOWS / "release-tag.yml").read_text(encoding="utf-8"))
JOBS = RELEASE["jobs"]
PACKAGE = "Fhi.Munin.Explorer"

# PyYAML reads the bare key «on» as true.
def triggers(workflow):
    return workflow.get("on", workflow.get(True))


def script(job, name):
    return next(step["run"] for step in JOBS[job]["steps"] if step.get("name") == name)


class WhoGetsTheToken(unittest.TestCase):
    def test_a_tag_only_starts_the_release_and_never_carries_it(self):
        self.assertEqual(["workflow_dispatch"], list(triggers(RELEASE)))
        self.assertEqual({"push": {"tags": ["v*"]}}, triggers(STARTER))
        self.assertEqual({"actions": "write"}, STARTER["permissions"])
        for job in STARTER["jobs"].values():
            self.assertNotIn("environment", job)
            self.assertNotIn("permissions", job)
            self.assertFalse([step for step in job["steps"] if "uses" in step])
        self.assertNotIn("secrets.", str(STARTER))

    def test_the_job_that_runs_the_tagged_code_holds_nothing(self):
        build = JOBS["build"]
        self.assertEqual({}, RELEASE["permissions"])
        self.assertEqual({"contents": "read"}, build["permissions"])
        self.assertNotIn("environment", build)
        self.assertNotIn("secrets.", str(build))

    def test_the_feed_token_is_in_one_step_of_one_job(self):
        found = [
            (path.name, line.strip())
            for path in WORKFLOWS.glob("*.y*ml")
            for line in path.read_text(encoding="utf-8").splitlines()
            if "secrets.ADO_PACKAGING_TOKEN" in line
        ]
        self.assertEqual([("release.yml", "NUGET_PUBLISH_TOKEN: ${{ secrets.ADO_PACKAGING_TOKEN }}")], found)
        self.assertIn("secrets.ADO_PACKAGING_TOKEN", str(JOBS["publish"]))

    def test_the_publish_job_takes_only_the_push_script_from_the_workflows_own_commit(self):
        checkouts = [step["with"] for step in JOBS["publish"]["steps"] if step.get("uses", "").startswith("actions/checkout@")]
        self.assertEqual(1, len(checkouts))
        self.assertEqual("${{ github.workflow_sha }}", checkouts[0]["ref"])
        self.assertEqual(["/scripts/push-packages.sh", "/global.json"], checkouts[0]["sparse-checkout"].split())

    def test_the_package_is_checked_before_the_step_with_the_token(self):
        names = [step.get("name") for step in JOBS["publish"]["steps"]]
        self.assertLess(names.index("Refuse a package or a tag that is not what was asked for"), names.index("Push to the internal feed"))

    def test_no_value_is_pasted_into_a_script(self):
        for workflow in (RELEASE, STARTER):
            for job in workflow["jobs"].values():
                for step in job["steps"]:
                    self.assertNotIn("${{", step.get("run", ""), step.get("name"))


class Sandbox(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.dir = Path(folder.name)
        self.output = self.dir / "output"
        self.output.touch()

    def run_step(self, job, name, cwd, path=None, **values):
        env = {
            "PATH": f"{path}:{os.environ['PATH']}" if path else os.environ["PATH"],
            "HOME": str(self.dir),
            "GITHUB_OUTPUT": str(self.output),
            "GITHUB_REPOSITORY": "o/r",
            **values,
        }
        # The runner's own way of running a step.
        return subprocess.run(
            ["bash", "-e", "-c", script(job, name)], cwd=cwd, env=env, capture_output=True, text=True, check=False
        )


class TheTag(Sandbox):
    STEP = "Read the version and the commit from the tag"

    def setUp(self):
        super().setUp()
        origin = self.dir / "origin"
        self.git(self.dir, "init", "-q", "-b", "main", str(origin))
        self.commit(origin, "one")
        self.git(origin, "tag", "v1.2.3")
        self.git(origin, "tag", "-a", "v1.2.4-beta.1", "-m", "annotated")
        self.on_main = self.git(origin, "rev-parse", "HEAD")
        self.git(origin, "tag", "v1.2")
        self.git(origin, "checkout", "-q", "-b", "side")
        self.commit(origin, "aside")
        self.git(origin, "tag", "v6.6.6")
        self.git(origin, "branch", "v7.7.7", "main")
        self.git(origin, "checkout", "-q", "main")
        self.commit(origin, "two")
        self.clone = self.dir / "clone"
        self.git(self.dir, "clone", "-q", str(origin), str(self.clone))

    def git(self, cwd, *args):
        identity = ["-c", "user.name=t", "-c", "user.email=t@example.invalid"]
        return subprocess.run(["git", *identity, *args], cwd=cwd, check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, repo, name):
        (repo / name).write_text(name)
        self.git(repo, "add", name)
        self.git(repo, "commit", "-q", "-m", name)

    def read(self, tag):
        return self.run_step("build", self.STEP, self.clone, TAG=tag)

    def test_a_tag_on_main_gives_its_version_and_its_commit_and_is_checked_out(self):
        for tag in ("v1.2.3", "v1.2.4-beta.1"):
            self.output.write_text("")
            result = self.read(tag)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertEqual(f"version={tag[1:]}\nsha={self.on_main}\n", self.output.read_text())
            self.assertEqual(self.on_main, self.git(self.clone, "rev-parse", "HEAD"))

    def test_a_tag_on_a_commit_main_does_not_have_is_refused_and_not_checked_out(self):
        before = self.git(self.clone, "rev-parse", "HEAD")
        result = self.read("v6.6.6")
        self.assertEqual(1, result.returncode)
        self.assertIn("not on origin/main", result.stdout)
        self.assertEqual("", self.output.read_text())
        self.assertEqual(before, self.git(self.clone, "rev-parse", "HEAD"))

    def test_a_name_that_is_a_branch_or_nothing_is_refused(self):
        for tag in ("v7.7.7", "v9.9.9"):
            result = self.read(tag)
            self.assertEqual(1, result.returncode, tag)
            self.assertIn("There is no tag", result.stdout)

    def test_anything_but_a_clean_version_is_refused_before_it_is_used(self):
        for tag in ("", "main", "1.2.3", "v1.2", "v01.2.3", "v1.2.3+build", "v1.2.3\nversion=9.9.9", "v1.2.3;id", "v1.2.3-$(id)", "v1.2.3 "):
            result = self.read(tag)
            self.assertEqual(1, result.returncode, repr(tag))
            self.assertIn("does not give a usable version", result.stdout, repr(tag))
            self.assertEqual("", self.output.read_text(), repr(tag))


class OnlyFromMain(Sandbox):
    def test_another_branch_is_refused(self):
        name = "Refuse to run from anything but main"
        self.assertEqual(0, self.run_step("build", name, self.dir, GITHUB_REF="refs/heads/main").returncode)
        self.assertEqual(1, self.run_step("build", name, self.dir, GITHUB_REF="refs/heads/mainly").returncode)


class ThePackage(Sandbox):
    STEP = "Refuse a package or a tag that is not what was asked for"

    def check(self, packed="1.2.3", tag_now="a" * 40, sha256=None):
        package = self.dir / "release" / "artifacts" / f"{PACKAGE}.1.2.3.nupkg"
        package.parent.mkdir(parents=True)
        with zipfile.ZipFile(package, "w") as archive:
            archive.writestr(f"{PACKAGE}.nuspec", f"<package>\n  <metadata>\n    <version>{packed}</version>\n  </metadata>\n</package>")
        tools = self.dir / "tools"
        tools.mkdir()
        gh = tools / "gh"
        gh.write_text(f"#!/bin/sh\necho {tag_now}\n")
        gh.chmod(gh.stat().st_mode | stat.S_IEXEC)
        digest = sha256 or hashlib.sha256(package.read_bytes()).hexdigest()
        return self.run_step("publish", self.STEP, self.dir, path=tools, TAG="v1.2.3", VERSION="1.2.3", SHA="a" * 40, SHA256=digest)

    def test_the_package_the_build_made_for_this_tag_passes(self):
        result = self.check()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_another_version_inside_the_package_is_refused(self):
        result = self.check(packed="1.2.4")
        self.assertEqual(1, result.returncode)
        self.assertIn("says it is version '1.2.4'", result.stdout)

    def test_another_package_than_the_build_made_is_refused(self):
        result = self.check(sha256="0" * 64)
        self.assertEqual(1, result.returncode)
        self.assertIn("not the package the build job made", result.stdout)

    def test_a_tag_moved_since_the_build_is_refused(self):
        result = self.check(tag_now="b" * 40)
        self.assertEqual(1, result.returncode)
        self.assertIn("points at", result.stdout)


if __name__ == "__main__":
    unittest.main()
