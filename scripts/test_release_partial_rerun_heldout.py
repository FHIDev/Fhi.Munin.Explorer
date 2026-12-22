#!/usr/bin/env python3
"""Held-out check: «Re-run failed jobs» of a release must not go on with a changelog another version took.

GitHub keeps the outputs of a job it does not run again, so a skipped check job decides nothing in the re-run.
Usage: timeout 170 python3 scripts/test_release_partial_rerun_heldout.py
"""

import math
import os
import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
WORKFLOW = yaml.safe_load((ROOT / ".github" / "workflows" / "release.yml").read_text(encoding="utf-8"))
JOBS = WORKFLOW["jobs"]
V1, V2 = "1.0.0", "1.1.0"
STAND_IN = "#!/usr/bin/env pwsh\nexit 0\n"  # the real floors script needs project files and an earlier tag
REPO = "FHIDev/Fhi.Munin.Explorer"


def run(cmd, cwd, check=True, env=None):
    done = subprocess.run(cmd, cwd=cwd, env=env, capture_output=True, text=True)
    if check and done.returncode != 0:
        raise AssertionError(f"{cmd} failed:\n{done.stdout}\n{done.stderr}")
    return done


# ---- a small evaluator for GitHub expressions; anything it does not know fails the test loudly ----

TOKEN = re.compile(r"\s*(?:('(?:[^']|'')*')|(\d+(?:\.\d+)?)|(==|!=|<=|>=|&&|\|\||[()!<>,])|([A-Za-z_][\w\-]*(?:\.[A-Za-z_][\w\-]*)*))")


def tokenize(text):
    tokens, pos = [], 0
    while text[pos:].strip():
        m = TOKEN.match(text, pos)
        if not m:
            raise AssertionError(f"cannot evaluate expression: {text!r}")
        pos = m.end()
        tokens.append(next((kind, g) for kind, g in zip("snop", m.groups()) if g is not None))
    return tokens


def to_number(v):
    if v is None:
        return 0.0
    if isinstance(v, bool):
        return float(v)
    if isinstance(v, (int, float)):
        return float(v)
    try:
        return float(v) if v.strip() else 0.0
    except ValueError:
        return math.nan


def truthy(v):
    return not (v is None or v is False or v == "" or v == 0 or (isinstance(v, float) and math.isnan(v)))


def loose_equal(a, b):
    if isinstance(a, str) and isinstance(b, str):
        return a.lower() == b.lower()
    if a is None and b is None:
        return True
    return to_number(a) == to_number(b)


def to_text(v):
    if v is None:
        return ""
    if isinstance(v, bool):
        return "true" if v else "false"
    if isinstance(v, float) and v.is_integer():
        return str(int(v))
    return str(v)


class Parser:
    def __init__(self, text, ctx):
        self.tokens, self.i, self.ctx = tokenize(text), 0, ctx

    def peek(self):
        return self.tokens[self.i] if self.i < len(self.tokens) else (None, None)

    def take(self, value=None):
        kind, got = self.peek()
        if value is not None and got != value:
            raise AssertionError(f"expected {value!r} in expression, got {got!r}")
        self.i += 1
        return kind, got

    def parse(self):
        value = self.or_()
        if self.i != len(self.tokens):
            raise AssertionError("trailing input in expression")
        return value

    def or_(self):
        v = self.and_()
        while self.peek()[1] == "||":
            self.take()
            r = self.and_()
            v = v if truthy(v) else r
        return v

    def and_(self):
        v = self.cmp()
        while self.peek()[1] == "&&":
            self.take()
            r = self.cmp()
            v = r if truthy(v) else v
        return v

    def cmp(self):
        v = self.unary()
        while self.peek()[1] in ("==", "!=", "<", ">", "<=", ">="):
            op = self.take()[1]
            r = self.unary()
            if op == "==":
                v = loose_equal(v, r)
            elif op == "!=":
                v = not loose_equal(v, r)
            else:
                a, b = to_number(v), to_number(r)
                v = {"<": a < b, ">": a > b, "<=": a <= b, ">=": a >= b}[op]
        return v

    def unary(self):
        if self.peek()[1] == "!":
            self.take()
            return not truthy(self.unary())
        return self.primary()

    def primary(self):
        kind, text = self.take()
        if kind == "s":
            return text[1:-1].replace("''", "'")
        if kind == "n":
            return float(text)
        if text == "(":
            v = self.or_()
            self.take(")")
            return v
        if kind != "p":
            raise AssertionError(f"unexpected {text!r} in expression")
        if self.peek()[1] == "(":
            self.take()
            args = []
            while self.peek()[1] != ")":
                args.append(self.or_())
                if self.peek()[1] == ",":
                    self.take()
            self.take(")")
            return self.call(text, args)
        if text in ("true", "false"):
            return text == "true"
        if text == "null":
            return None
        value = self.ctx
        for part in text.split("."):
            value = value.get(part) if isinstance(value, dict) else None
        return value

    @staticmethod
    def call(name, a):
        lname = name.lower()
        if lname in ("success", "always"):
            return True
        if lname in ("failure", "cancelled"):
            return False
        if lname == "contains":
            return to_text(a[1]).lower() in to_text(a[0]).lower()
        if lname == "startswith":
            return to_text(a[0]).lower().startswith(to_text(a[1]).lower())
        if lname == "endswith":
            return to_text(a[0]).lower().endswith(to_text(a[1]).lower())
        if lname == "format":
            return re.sub(r"\{(\d+)\}", lambda m: to_text(a[1 + int(m.group(1))]), to_text(a[0]))
        raise AssertionError(f"cannot evaluate the function {name}()")


def evaluate(text, ctx):
    text = str(text).strip()
    if text.startswith("${{") and text.endswith("}}"):
        text = text[3:-2]
    return Parser(text, ctx).parse()


def interpolate(text, ctx):
    return re.sub(r"\$\{\{(.*?)\}\}", lambda m: to_text(evaluate(m.group(1), ctx)), str(text))


def parse_kv(text):
    out, lines, i = {}, text.splitlines(), 0
    while i < len(lines):
        line = lines[i]
        i += 1
        heredoc = re.match(r"^([^=<]+)<<(.+)$", line)
        if heredoc:
            body = []
            while i < len(lines) and lines[i] != heredoc.group(2):
                body.append(lines[i])
                i += 1
            i += 1
            out[heredoc.group(1)] = "\n".join(body)
        elif "=" in line:
            key, _, value = line.partition("=")
            out[key] = value
    return out


# ---- the repository, and the run of one tag ----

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
        (self.dev / "changelog.d" / name).write_text(f"category: {category}\n- {text}\n")

    def tag(self, name):
        self.git("tag", name)
        self.git("push", "-q", "origin", name)

    def head(self):
        return self.git("rev-parse", "HEAD").stdout.strip()

    def release(self, version, tag, merge):
        self.git("fetch", "-q", "origin")
        run(["./scripts/release-changelog.sh", version, "--tag-sha", tag, "--base", "origin/main"], self.dev, True, self.env)
        if merge:
            self.git("merge", "-q", "--ff-only", f"changelog/v{version}")
            self.git("push", "-q", "origin", "main")
            self.git("push", "-q", "origin", f":refs/heads/changelog/v{version}")
            self.git("branch", "-q", "-D", f"changelog/v{version}")

    def changelog_branches_of(self, version):
        refs = run(["git", "for-each-ref", "--format=%(refname)"], self.origin).stdout.split()
        return [r for r in refs if r.startswith(f"refs/heads/changelog/v{version}")]


class Run:
    """One workflow run: its identity stays the same across attempts, and so do the outputs of jobs that are not run again."""

    def __init__(self, box: Sandbox, tag: str):
        self.box, self.tag = box, tag
        self.workflow_sha = box.head()  # main when the run started; a re-run keeps it
        self.kept = {}  # job -> outputs of the attempt in which it succeeded
        self.dirs = 0

    def github(self, attempt):
        return {"run_attempt": str(attempt), "run_id": "7001", "run_number": "12", "ref": "refs/heads/main", "ref_name": "main",
                "sha": self.workflow_sha, "workflow_sha": self.workflow_sha, "repository": REPO, "event_name": "workflow_dispatch",
                "actor": "t", "server_url": "https://github.com", "workflow": "Release", "event": {"inputs": {"tag": self.tag}}}

    def runner_env(self, attempt, github, scratch, workspace):
        env = {k: v for k, v in os.environ.items() if not k.startswith(("GITHUB_", "RUNNER_"))}
        env.update({
            "CI": "true", "GITHUB_ACTIONS": "true", "GIT_TERMINAL_PROMPT": "0", "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@example.com",
            "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@example.com", "GITHUB_RUN_ATTEMPT": str(attempt), "GITHUB_RUN_ID": github["run_id"],
            "GITHUB_RUN_NUMBER": github["run_number"], "GITHUB_REF": github["ref"], "GITHUB_REF_NAME": "main", "GITHUB_REF_TYPE": "branch",
            "GITHUB_SHA": self.workflow_sha, "GITHUB_WORKFLOW_SHA": self.workflow_sha, "GITHUB_REPOSITORY": REPO,
            "GITHUB_EVENT_NAME": "workflow_dispatch", "GITHUB_WORKFLOW": "Release", "GITHUB_ACTOR": "t", "GITHUB_WORKSPACE": str(workspace),
            "GITHUB_SERVER_URL": "https://github.com", "RUNNER_TEMP": str(scratch / "runner"), "RUNNER_OS": "Linux",
            "GITHUB_OUTPUT": str(scratch / "output"), "GITHUB_ENV": str(scratch / "envfile"), "GITHUB_PATH": str(scratch / "pathfile"),
            "GITHUB_STEP_SUMMARY": str(scratch / "summary"), "GITHUB_STATE": str(scratch / "state")})
        return env

    def checkout(self, step, ctx, scratch):
        target = scratch / "workspace"
        run(["git", "clone", "-q", str(self.box.origin), str(target)], self.box.base)
        ref = interpolate((step.get("with") or {}).get("ref", ""), ctx) or ctx["github"]["sha"]
        run(["git", "checkout", "-q", "--detach", ref], target)
        run(["git", "branch", "-q", "-D", "main"], target)  # actions/checkout leaves a detached head
        return target

    def job(self, job_id, attempt):
        """Runs one job as far as the test needs. Returns 'success' or 'failure' (a step failed)."""
        job = JOBS[job_id]
        self.dirs += 1
        scratch = Path(tempfile.mkdtemp(dir=self.box.base))
        (scratch / "runner").mkdir()
        (scratch / "workspace").mkdir()
        github = self.github(attempt)
        needs = {n: {"outputs": self.kept.get(n, {}), "result": "success"} for n in ([job["needs"]] if isinstance(job.get("needs"), str) else job.get("needs", []))}
        ctx = {"github": github, "inputs": {"tag": self.tag}, "needs": needs, "steps": {}, "env": {}, "vars": {}, "secrets": {}, "runner": {"temp": str(scratch / "runner")}}
        if "if" in job and not truthy(evaluate(job["if"], ctx)):
            raise AssertionError(f"job {job_id} is skipped by its own condition; the test does not model that")
        steps = job["steps"]
        if job_id == "build":
            names = [s.get("name") for s in steps]
            if "Restore" not in names:
                raise AssertionError("the build job has no «Restore» step, so there is no point to stop at")
            steps = steps[: names.index("Restore")]
        if job_id == "changelog":
            last = [i for i, s in enumerate(steps) if "release-changelog.sh" in s.get("run", "")]
            if not last:
                raise AssertionError("the changelog job does not call release-changelog.sh")
            steps = steps[: last[-1] + 1]
        job_env = {**(WORKFLOW.get("env") or {}), **(job.get("env") or {})}
        extra, workspace, failed = {}, scratch / "workspace", False
        for number, step in enumerate(steps):
            if "if" in step and not truthy(evaluate(step["if"], ctx)):
                continue
            if "uses" in step:
                if step["uses"].startswith("actions/checkout"):
                    workspace = self.checkout(step, ctx, scratch)
                continue
            env = self.runner_env(attempt, github, scratch, workspace)
            env.update(extra)
            for key, value in {**job_env, **(step.get("env") or {})}.items():
                env[key] = interpolate(value, ctx)
            if step.get("shell", "bash") != "bash":
                raise AssertionError("the test only runs bash steps")
            for name in ("output", "envfile", "pathfile", "summary", "state"):
                (scratch / name).write_text("")
            script = scratch / f"step-{number}.sh"
            script.write_text(interpolate(step["run"], ctx))
            cwd = workspace / step["working-directory"] if "working-directory" in step else workspace
            done = subprocess.run(["bash", "--noprofile", "--norc", "-e", str(script)], cwd=cwd, env=env, capture_output=True, text=True)
            extra.update(parse_kv((scratch / "envfile").read_text()))
            outputs = parse_kv((scratch / "output").read_text())
            if step.get("id"):
                ctx["steps"][step["id"]] = {"outputs": outputs, "outcome": "success" if done.returncode == 0 else "failure"}
            if done.returncode != 0 and not step.get("continue-on-error"):
                failed = True
                break
        self.pending = {k: interpolate(v, ctx) for k, v in (job.get("outputs") or {}).items()}
        return "failure" if failed else "success"

    def attempt(self, jobs, attempt, fail_after=None):
        """Runs the jobs in order, stopping at the first that fails. `fail_after` names a job that fails past the steps the test runs.
        Returns the name of the job that was refused, or None."""
        for job_id in jobs:
            if self.job(job_id, attempt) == "failure":
                return job_id
            if job_id == fail_after:
                return None  # failed for some other reason, later in the job: no outputs kept
            self.kept[job_id] = self.pending
        return None


class PartialRerun(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.box = Sandbox(Path(self.tmp.name))

    def tag_v1(self):
        self.box.add_fragment("a.md", "Added", "Alpha.")
        self.box.add_fragment("b.md", "Fixed", "Beta.")
        self.box.commit("v1 content")
        self.box.tag(f"v{V1}")
        return Run(self.box, f"v{V1}")

    def release_v2(self, merge):
        self.box.add_fragment("c.md", "Added", "Gamma.")
        self.box.commit("v2 content")
        self.box.tag(f"v{V2}")
        self.box.release(V2, f"v{V2}", merge)

    def assert_refused(self, refused):
        self.assertIsNotNone(refused)
        self.assertEqual([], self.box.changelog_branches_of(V1))

    def test_a_rerun_of_failed_jobs_when_the_later_version_has_its_branch_up_is_refused(self):
        r = self.tag_v1()
        self.assertIsNone(r.attempt(["check", "build"], 1, fail_after="build"))  # build fails past «Restore»
        self.release_v2(merge=False)
        self.assert_refused(r.attempt(["build", "changelog"], 2))

    def test_a_rerun_of_failed_jobs_when_a_later_change_reused_a_fragment_name_is_refused(self):
        r = self.tag_v1()
        self.assertIsNone(r.attempt(["check", "build"], 1, fail_after="build"))
        self.release_v2(merge=True)
        self.box.add_fragment("a.md", "Fixed", "A different change entirely.")
        self.box.commit("later pull request")
        self.assert_refused(r.attempt(["build", "changelog"], 2))

    def test_a_rerun_of_only_the_changelog_job_after_the_later_version_merged_is_refused(self):
        r = self.tag_v1()
        self.assertIsNone(r.attempt(["check", "build", "changelog"], 1, fail_after="changelog"))  # fails before it pushes
        self.release_v2(merge=True)
        self.assert_refused(r.attempt(["changelog"], 2))

    def test_a_release_nobody_re_ran_passes(self):
        r = self.tag_v1()
        self.assertIsNone(r.attempt(["check", "build", "changelog"], 1))

    def test_running_all_jobs_again_with_the_version_still_first_in_line_passes(self):
        r = self.tag_v1()
        self.assertIsNone(r.attempt(["check", "build"], 1, fail_after="build"))
        self.assertIsNone(r.attempt(["check", "build", "changelog"], 2))


if __name__ == "__main__":
    unittest.main()
