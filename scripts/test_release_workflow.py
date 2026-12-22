#!/usr/bin/env python3
"""The release can't be rehearsed before it is on main, so this runs the steps that refuse, and holds who gets the token.

Usage: python3 scripts/test_release_workflow.py
"""

import hashlib
import os
import re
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


def named(job, name):
    return next(step for step in JOBS[job]["steps"] if step.get("name") == name)


def script(job, name):
    return named(job, name)["run"]


def uses(job, action):
    found = [step.get("with", {}) for step in JOBS[job]["steps"] if step.get("uses", "").startswith(action)]
    assert len(found) == 1, f"{job} has {len(found)} steps that use {action}"
    return found[0]


def checkout(job):
    return uses(job, "actions/checkout@")


class WhoGetsTheToken(unittest.TestCase):
    def test_a_tag_only_starts_the_release_and_never_carries_it(self):
        self.assertEqual(["workflow_dispatch"], list(triggers(RELEASE)))
        self.assertEqual({"push": {"tags": ["v*"]}}, triggers(STARTER))
        self.assertEqual({"actions": "write"}, STARTER["permissions"])
        for job in STARTER["jobs"].values():
            self.assertNotIn("environment", job)
            self.assertNotIn("permissions", job)
            self.assertFalse([step for step in job["steps"] if "uses" in step])
        self.assertNotRegex(str(STARTER), r"\bsecrets\b")

    def test_the_tag_starts_the_release_on_main(self):
        command = STARTER["jobs"]["start"]["steps"][0]["run"]
        self.assertIn("actions/workflows/release.yml/dispatches", command)
        self.assertIn("-f ref=main ", command)
        self.assertIn('-f "inputs[tag]=$GITHUB_REF_NAME"', command)

    def test_the_job_that_runs_the_tagged_code_holds_nothing(self):
        self.assertEqual({}, RELEASE["permissions"])
        for name in ("check", "build"):
            self.assertEqual({"contents": "read"}, JOBS[name]["permissions"])
            self.assertNotIn("environment", JOBS[name])
            self.assertNotRegex(str(JOBS[name]), r"\bsecrets\b")
            self.assertIs(False, checkout(name)["persist-credentials"])
        tagged = [name for name in JOBS if checkout(name).get("ref") == "${{ needs.check.outputs.sha }}"]
        self.assertEqual(["build"], tagged)

    def test_the_jobs_that_may_write_run_only_the_workflows_own_commit(self):
        for name in ("changelog", "publish"):
            self.assertEqual("github-app", JOBS[name]["environment"])
            self.assertEqual({"contents": "write"}, JOBS[name]["permissions"])
            self.assertEqual("${{ github.workflow_sha }}", checkout(name)["ref"])

    def test_only_the_push_step_is_given_the_feed_token(self):
        # The bare name, so another way of writing the expression is found too.
        given = [
            (job, step.get("name"))
            for job, body in JOBS.items()
            for step in body["steps"]
            if "ADO_PACKAGING_TOKEN" in str({**step, "run": ""})
        ]
        self.assertEqual([("publish", "Push to the internal feed")], given)
        outside_steps = [RELEASE.get("env"), *[{**body, "steps": None} for body in JOBS.values()]]
        self.assertNotIn("ADO_PACKAGING_TOKEN", str(outside_steps))
        others = [path.name for path in WORKFLOWS.glob("*.y*ml") if "ADO_PACKAGING_TOKEN" in path.read_text(encoding="utf-8")]
        self.assertEqual(["release.yml"], others)

    def test_the_app_key_is_only_in_the_changelog_job(self):
        self.assertEqual(["changelog"], [name for name in JOBS if "MUNIN_APP_PRIVATE_KEY" in str(JOBS[name])])

    def test_the_publish_job_takes_only_the_push_script(self):
        self.assertEqual(["/scripts/push-packages.sh", "/global.json"], checkout("publish")["sparse-checkout"].split())
        self.assertIs(False, checkout("publish")["sparse-checkout-cone-mode"])
        self.assertIs(False, checkout("publish")["persist-credentials"])

    def test_the_package_is_checked_before_the_step_with_the_token(self):
        names = [step.get("name") for step in JOBS["publish"]["steps"]]
        self.assertLess(names.index("Refuse a package or a tag that is not what was asked for"), names.index("Push to the internal feed"))

    def test_no_value_is_pasted_into_a_script(self):
        for workflow in (RELEASE, STARTER):
            for job in workflow["jobs"].values():
                for step in job["steps"]:
                    self.assertNotIn("${{", step.get("run", ""), step.get("name"))


class WhatOneJobHandsToTheNext(unittest.TestCase):
    def test_every_output_that_is_read_exists_in_a_job_that_is_waited_for(self):
        for name, body in JOBS.items():
            needs = body.get("needs", [])
            needs = [needs] if isinstance(needs, str) else needs
            for source, output in re.findall(r"needs\.(\w+)\.outputs\.(\w+)", str(body)):
                self.assertIn(source, needs, name)
                self.assertIn(output, JOBS[source]["outputs"], name)

    def test_every_step_that_asks_for_the_tag_gets_the_one_the_run_was_started_with(self):
        given = [step["env"]["TAG"] for body in JOBS.values() for step in body["steps"] if "TAG" in step.get("env", {})]
        self.assertEqual({"${{ inputs.tag }}"}, set(given))

    def test_the_publish_job_compares_with_what_the_other_jobs_found(self):
        given = {"VERSION": "check.outputs.version", "SHA": "check.outputs.sha", "SHA256": "build.outputs.sha256"}
        for name in ("Refuse a package or a tag that is not what was asked for", "Push to the internal feed"):
            env = named("publish", name)["env"]
            for key in given.keys() & env.keys():
                self.assertEqual("${{ needs." + given[key] + " }}", env[key], f"{name}: {key}")

    def test_only_one_release_runs_at_a_time_and_a_running_one_is_not_cut_off(self):
        # Side by side, a second tag could pass the guard while the first one's changelog branch is not up yet.
        self.assertEqual({"group": "release", "cancel-in-progress": False}, RELEASE["concurrency"])

    def test_every_step_output_that_is_read_comes_from_a_step_of_the_job(self):
        for name, body in JOBS.items():
            ids = {step.get("id") for step in body["steps"]}
            for step_id in re.findall(r"steps\.([\w-]+)\.outputs\.", str(body)):
                self.assertIn(step_id, ids, name)

    def test_each_output_is_the_one_its_name_says(self):
        given = {name: body["outputs"] for name, body in JOBS.items() if "outputs" in body}
        self.assertEqual("${{ steps.tag.outputs.version }}", given["check"]["version"])
        self.assertEqual("${{ steps.tag.outputs.sha }}", given["check"]["sha"])
        self.assertEqual("${{ steps.packed.outputs.sha256 }}", given["build"]["sha256"])

    def test_the_jobs_that_read_earlier_tags_and_main_fetch_all_of_it(self):
        for name in ("check", "build", "changelog"):
            self.assertEqual(0, checkout(name)["fetch-depth"], name)

    def test_the_build_only_rehearses_the_changelog_and_the_changelog_job_does_it(self):
        self.assertIn("release-changelog.sh", script("build", "Write this version's release notes"))
        self.assertIn("--dry-run", script("build", "Write this version's release notes"))
        real = script("changelog", "Assemble the changelog for this tag")
        self.assertIn("release-changelog.sh", real)
        self.assertNotIn("--dry-run", real)

    def test_nothing_is_published_before_the_changelog_branch_is_up(self):
        # The next release's guard looks for that branch, and publish reads nothing from the job.
        self.assertIn("changelog", JOBS["publish"]["needs"])
        self.assertIn("build", JOBS["changelog"]["needs"])

    def test_the_publish_job_looks_where_the_package_and_the_notes_land(self):
        upload = uses("build", "actions/upload-artifact@")
        download = uses("publish", "actions/download-artifact@")
        self.assertEqual(upload["name"], download["name"])
        self.assertEqual("error", upload["if-no-files-found"])
        self.assertEqual(1, upload["retention-days"])
        self.assertIs(True, upload["overwrite"])
        # The files keep their folders from the workspace root, which is what the two paths have in common.
        package, notes = [f"{download['path']}/{path}" for path in upload["path"].split("\n") if path]
        package = package.replace("${{ needs.check.outputs.version }}", "$VERSION")
        self.assertIn(f'package="{package}"', script("publish", "Refuse a package or a tag that is not what was asked for"))
        self.assertIn(f'push-packages.sh {package.rsplit("/", 1)[0]} "$VERSION"', script("publish", "Push to the internal feed"))
        self.assertEqual(notes, uses("publish", "softprops/action-gh-release@")["body_path"])

    def test_the_github_release_is_made_for_the_tag(self):
        self.assertEqual("${{ inputs.tag }}", uses("publish", "softprops/action-gh-release@")["tag_name"])


class Sandbox(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.dir = Path(folder.name)
        self.output = self.dir / "output"
        self.output.touch()

    def run_step(self, job, name, cwd, path=None, **values):
        # The step has to be given the same names itself, or it passes here and refuses every real release.
        given = {key for key in values if not key.startswith(("GITHUB_", "RUNNER_"))}
        self.assertEqual(set(named(job, name).get("env", {})), given)
        env = {
            "PATH": f"{path}{os.pathsep}{os.environ['PATH']}" if path else os.environ["PATH"],
            "HOME": str(self.dir),
            "GITHUB_OUTPUT": str(self.output),
            "GITHUB_REPOSITORY": "o/r",
            "GITHUB_STEP_SUMMARY": str(self.dir / "summary"),
            "RUNNER_TEMP": str(self.dir),
            **values,
        }
        # The runner's own way of running a step.
        return subprocess.run(
            ["bash", "-e", "-c", script(job, name)], cwd=cwd, env=env, capture_output=True, text=True, check=False
        )


    def git(self, cwd, *args):
        identity = ["-c", "user.name=t", "-c", "user.email=t@example.invalid"]
        return subprocess.run(["git", *identity, *args], cwd=cwd, check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, repo, name, text=""):
        (repo / name).write_text(text or name)
        self.git(repo, "add", name)
        self.git(repo, "commit", "-q", "-m", name)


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

    def read(self, tag):
        return self.run_step("check", self.STEP, self.clone, TAG=tag)

    def test_a_tag_on_main_gives_its_version_and_its_commit(self):
        for tag in ("v1.2.3", "v1.2.4-beta.1"):
            self.output.write_text("")
            result = self.read(tag)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertEqual(f"version={tag[1:]}\nsha={self.on_main}\n", self.output.read_text())

    def test_a_tag_on_a_commit_main_does_not_have_is_refused(self):
        result = self.read("v6.6.6")
        self.assertEqual(1, result.returncode)
        self.assertIn("not on origin/main", result.stdout)
        self.assertEqual("", self.output.read_text())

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


class AnEarlierChangelog(Sandbox):
    STEP = "Refuse to publish while an earlier version's changelog never landed"

    def publish(self, version, on_main, *branches):
        origin = self.dir / "origin"
        self.git(self.dir, "init", "-q", "-b", "main", str(origin))
        self.commit(origin, "CHANGELOG.md", on_main)
        for branch in branches:
            self.git(origin, "branch", f"changelog/v{branch}")
        clone = self.dir / "clone"
        self.git(self.dir, "clone", "-q", str(origin), str(clone))
        return self.run_step("check", self.STEP, clone, VERSION=version)

    def test_a_branch_whose_section_is_not_on_main_is_refused_and_named(self):
        result = self.publish("1.3.0", "## 1.2.2\n", "1.2.2", "1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("never landed for: 1.2.3 ", result.stdout)

    def test_a_section_that_is_on_main_passes(self):
        result = self.publish("1.3.0", "# Changelog\n\n## 1.2.3 (2026-12-22)\n", "1.2.3")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_the_versions_own_branch_passes_so_the_same_tag_can_be_run_again(self):
        result = self.publish("1.2.3", "# Changelog\n", "1.2.3")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_a_heading_that_only_looks_like_the_version_does_not_count(self):
        result = self.publish("1.3.0", "## 1.2.30\n### 1.2.3\n## 1x2.3\n", "1.2.3")
        self.assertEqual(1, result.returncode)


class NotesAnotherVersionTook(Sandbox):
    CHECK = "Refuse a tag whose release notes went out with another version"
    BUILD = "Refuse empty notes for a commit that has fragments"

    def check(self, tag, on_main, *tags):
        repo = self.dir / "repo"
        self.git(self.dir, "init", "-q", "-b", "main", str(repo))
        for name in ("v1.2.2", "v1.2.3", "v1.3.0"):
            self.commit(repo, name)
            if name in (tag, *tags):
                self.git(repo, "tag", name)
        (self.dir / "changelog-on-main.md").write_text(on_main)
        return self.run_step("check", self.CHECK, repo, TAG=tag, VERSION=tag[1:], SHA=self.git(repo, "rev-parse", tag))

    def test_a_tag_that_a_released_later_version_has_is_refused(self):
        result = self.check("v1.2.3", "## 1.3.0 (2026-12-22)\n", "v1.3.0")
        self.assertEqual(1, result.returncode)
        self.assertIn("v1.3.0 has this commit too", result.stdout)

    def test_a_later_tag_that_took_nothing_does_not_count(self):
        self.assertEqual(0, self.check("v1.2.3", "### 1.3.0\n## 1.3.01\n## 1x3.0\n", "v1.3.0").returncode)

    def test_an_earlier_released_version_does_not_count(self):
        self.assertEqual(0, self.check("v1.2.3", "## 1.2.2\n", "v1.2.2").returncode)

    def test_a_tag_whose_own_section_is_on_main_can_be_run_again(self):
        self.assertEqual(0, self.check("v1.2.3", "## 1.3.0\n## 1.2.3\n", "v1.3.0").returncode)

    def build(self, notes, *files):
        repo = self.dir / "repo"
        self.git(self.dir, "init", "-q", "-b", "main", str(repo))
        (repo / "changelog.d").mkdir()
        for name in files:
            self.commit(repo, f"changelog.d/{name}")
        (repo / "release-notes.md").write_text(notes)
        return self.run_step("build", self.BUILD, repo, SHA=self.git(repo, "rev-parse", "HEAD"))

    def test_empty_notes_are_refused_only_when_the_commit_has_fragments(self):
        self.assertEqual(1, self.build("", "README.md", "one.md").returncode)

    def test_notes_for_a_commit_with_fragments_pass(self):
        self.assertEqual(0, self.build("- One.\n", "README.md", "one.md").returncode)

    def test_a_commit_with_no_fragment_may_have_no_notes(self):
        self.assertEqual(0, self.build("", "README.md", "notes.txt").returncode)

    def test_both_refusals_come_before_anything_leaves_the_run(self):
        steps = [step.get("name") for step in JOBS["build"]["steps"]]
        self.assertLess(steps.index("Write this version's release notes"), steps.index(self.BUILD))
        self.assertLess(steps.index(self.BUILD), steps.index("Pack"))
        steps = [step.get("name") for step in JOBS["check"]["steps"]]
        # It reads the file that step writes.
        self.assertLess(steps.index(AnEarlierChangelog.STEP), steps.index(self.CHECK))


class ARerunWithoutTheCheck(Sandbox):
    STEP = "Refuse a re-run that skipped the check job"

    def test_only_the_attempt_that_checked_the_tag_goes_on(self):
        for job in ("build", "changelog"):
            self.assertEqual(0, self.run_step(job, self.STEP, self.dir, CHECKED="2", GITHUB_RUN_ATTEMPT="2").returncode)
            result = self.run_step(job, self.STEP, self.dir, CHECKED="1", GITHUB_RUN_ATTEMPT="2")
            self.assertEqual(1, result.returncode)
            self.assertIn("Re-run all jobs", result.stdout)

    def test_the_attempt_is_the_check_jobs_own_and_comes_first(self):
        self.assertEqual("${{ github.run_attempt }}", JOBS["check"]["outputs"]["attempt"])
        for job in ("build", "changelog"):
            self.assertEqual(self.STEP, JOBS[job]["steps"][0]["name"])
            self.assertEqual({"CHECKED": "${{ needs.check.outputs.attempt }}"}, named(job, self.STEP)["env"])


class TheToken(Sandbox):
    def test_a_missing_token_is_refused_before_the_push(self):
        result = self.run_step("publish", "Push to the internal feed", self.dir, NUGET_PUBLISH_TOKEN="", VERSION="1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("ADO_PACKAGING_TOKEN is not in the github-app environment", result.stdout)


class OnlyFromMain(Sandbox):
    def test_another_branch_is_refused(self):
        name = "Refuse to run from anything but main"
        self.assertEqual(0, self.run_step("check", name, self.dir, GITHUB_REF="refs/heads/main").returncode)
        self.assertEqual(1, self.run_step("check", name, self.dir, GITHUB_REF="refs/heads/mainly").returncode)


# The stand-in for gh is a shell script, which Windows would pass over for a real gh.
@unittest.skipIf(os.name == "nt", "needs an executable shell script on PATH")
class ThePackage(Sandbox):
    STEP = "Refuse a package or a tag that is not what was asked for"

    def check(self, packed="1.2.3", name=PACKAGE, tag_now="a" * 40, sha256=None):
        package = self.dir / "release" / "artifacts" / f"{PACKAGE}.1.2.3.nupkg"
        package.parent.mkdir(parents=True)
        with zipfile.ZipFile(package, "w") as archive:
            archive.writestr(f"{PACKAGE}.nuspec", f"<package>\n  <metadata>\n    <id>{name}</id>\n    <version>{packed}</version>\n  </metadata>\n</package>")
        tools = self.dir / "tools"
        tools.mkdir()
        gh = tools / "gh"
        gh.write_text(f"#!/bin/sh\n[ \"$*\" = 'api repos/o/r/commits/refs%2Ftags%2Fv1.2.3 --jq .sha' ] && echo {tag_now}\n")
        gh.chmod(gh.stat().st_mode | stat.S_IEXEC)
        digest = sha256 or hashlib.sha256(package.read_bytes()).hexdigest()
        return self.run_step("publish", self.STEP, self.dir, path=tools, GH_TOKEN="t", TAG="v1.2.3", VERSION="1.2.3", SHA="a" * 40, SHA256=digest)

    def test_the_package_the_build_made_for_this_tag_passes(self):
        result = self.check()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_another_version_inside_the_package_is_refused(self):
        result = self.check(packed="1.2.4")
        self.assertEqual(1, result.returncode)
        self.assertIn(f"says it is '{PACKAGE} v1.2.4'", result.stdout)

    def test_another_name_inside_the_package_is_refused(self):
        result = self.check(name="Fhi.Something.Else")
        self.assertEqual(1, result.returncode)
        self.assertIn("says it is 'Fhi.Something.Else v1.2.3'", result.stdout)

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
