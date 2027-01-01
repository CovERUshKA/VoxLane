"""Offline fixtures only. Run python3 -B -m unittest discover -s .github/maintenance."""
import base64
import datetime as dt
import unittest
from unittest.mock import patch

import patches as p

BASE, HEAD, OLD, NEW = [c * 40 for c in "abcd"]
BOT = dict(id=49699333, login="dependabot[bot]", type="Bot")
NOW = dt.datetime(2021, 1, 1, tzinfo=dt.timezone.utc)
EVIL = '$(touch bad) " & python -c "raise SystemExit()" ' + chr(10) + '::error::do not execute'
CHECKS = f"/commits/{HEAD}/check-runs?filter=all&per_page=100"
STATUS = f"/commits/{HEAD}/status?per_page=100"


def fixture(repo):
    path, package, jobs = p.POLICIES[repo]
    origin = dict(full_name=repo, id=1)
    pr = dict(number=4, user=BOT, draft=False, merged=False, state="open", labels=[], title=EVIL, body=EVIL,
              created_at="2020-12-01T00:00:00Z", mergeable=True, mergeable_state="clean",
              head=dict(sha=HEAD, ref=f"dependabot/nuget/{package}-2.2.3", repo=origin),
              base=dict(sha=BASE, ref="main", repo=origin), commits=1, additions=1, deletions=1, changed_files=1)
    checks = [dict(name=name, head_sha=HEAD, status="completed", conclusion="success",
                   app=dict(slug="github-actions", id=15368)) for name in sorted(jobs)]
    checks.append(dict(checks[0], name="Adjust Configuration", conclusion="skipped"))
    checks.append(dict(checks[0], app={"slug": "github-advanced-security", "id": 57789}, name="CodeQL"))
    data = {
        "/pulls?state=open&base=main&per_page=100": [dict(number=4, user=BOT)],
        "/pulls/4": pr,
        "/commits/" + HEAD: dict(sha=HEAD, parents=[dict(sha=BASE)], author=BOT,
                                  commit={"committer": {"date": "2020-12-01T00:01:00Z"}, "verification": {"verified": True}}),
        "/git/ref/heads/main": {"object": {"sha": BASE}},
        CHECKS: dict(check_runs=checks, total_count=len(checks)),
        STATUS: dict(sha=HEAD, total_count=0, statuses=[]),
        "/pulls/4/reviews?per_page=100": [],
    }
    for commit, digest, version in [(BASE, OLD, "2.2.1"), (HEAD, NEW, "2.2.3")]:
        content = f'  <PackageReference Include="{package}" Version="{version}" />\r\n'.encode()
        data[f"/git/trees/{commit}?recursive=1"] = dict(truncated=False, tree=[
            dict(path=path, type="blob", mode="100644", sha=digest),
            dict(path="other", type="blob", mode="100644", sha=OLD)])
        data["/git/blobs/" + digest] = dict(sha=digest, encoding="base64", size=len(content),
                                            content=base64.b64encode(content))
    return data


class Policy(unittest.TestCase):
    def setUp(self):
        self.repo = "CovERUshKA/VoxLane"
        self.data = fixture(self.repo)
        self.writes = []

    def api(self, path, body=None):
        if body is not None:
            self.writes.append((path, body))
            return {"merged": True}
        return self.data[path]

    def evaluate(self):
        p.evaluate(self.api, self.repo, 1, BASE, 4, True, NOW)

    def test_both_policies_sha_lock_no_supplied_text(self):
        for repo, (_, package, _) in p.POLICIES.items():
            self.repo, self.data, self.writes = repo, fixture(repo), []
            self.evaluate()
            self.assertEqual(self.writes, [("/pulls/4/merge", dict(sha=HEAD, merge_method="squash",
                commit_title=f"Update {package} to 2.2.3", commit_message=""))])

    def test_context_and_preview(self):
        env = dict(GITHUB_REPOSITORY=self.repo, GITHUB_REF="refs/heads/main", GITHUB_SHA=BASE,
                   GITHUB_REPOSITORY_ID="1", GITHUB_EVENT_NAME="workflow_dispatch", GH_TOKEN="mock")
        with patch.object(p, "GitHub", return_value=self.api):
            p.main(env)
            self.assertFalse(self.writes)
            for change in (dict(GITHUB_REF="refs/pull/4/head"), dict(GITHUB_REPOSITORY="fork/VoxLane"),
                           dict(GITHUB_EVENT_NAME="pull_request_target")):
                with self.assertRaises(p.Skip):
                    p.main({**env, **change})
            p.main({**env, "GITHUB_EVENT_NAME": "schedule"})
            self.assertEqual(len(self.writes), 1)

    def test_rejections(self):
        pr, tree = "/pulls/4", f"/git/trees/{HEAD}?recursive=1"
        for path, replacement in [
            ((pr, "draft"), True), ((pr, "user"), dict(BOT, id=1)), ((pr, "labels"), [{"name": "HoLd"}]),
            ((pr, "changed_files"), 2), ((pr, "head", "repo"), dict(id=2, full_name=self.repo)),
            ((pr, "head", "ref"), "dependabot/nuget/" + EVIL), ((pr, "head", "sha"), EVIL),
            ((pr, "created_at"), "2020-12-31T12:00:00Z"), ((pr, "mergeable_state"), "blocked"),
            (("/commits/" + HEAD, "commit", "committer", "date"), "2020-12-31T12:00:00Z"),
            (("/commits/" + HEAD, "parents"), [dict(sha=OLD)]),
            (("/commits/" + HEAD, "commit", "verification", "verified"), False),
            (("/git/ref/heads/main", "object", "sha"), OLD),
            ((pr + "/reviews?per_page=100",), [dict(state="CHANGES_REQUESTED")]),
            ((CHECKS, "check_runs", 0, "name"), "unrelated"), ((CHECKS, "check_runs", 0, "app", "id"), 1),
            ((CHECKS, "check_runs", 0, "conclusion"), "skipped"),
            ((CHECKS, "check_runs", -2, "conclusion"), "failure"),
            ((CHECKS, "check_runs", -2, "name"), "review"),
            ((CHECKS, "check_runs", -1, "name"), "not-codeql"), ((CHECKS, "total_count"), 101),
            ((CHECKS, "check_runs", 0, "conclusion"), "failure"), ((CHECKS, "check_runs", 0, "status"), "queued"),
            ((STATUS,), dict(sha=HEAD, total_count=1, statuses=[dict(state="pending")])),
            ((tree, "truncated"), True), ((tree, "tree", 0, "mode"), "120000"),
            ((tree, "tree", 1, "sha"), NEW),
        ]:
            with self.subTest(path=path), self.assertRaises(p.Skip):
                self.data = fixture(self.repo)
                target = self.data
                for field in path[:-1]:
                    target = target[field]
                target[path[-1]] = replacement
                self.evaluate()
        self.assertFalse(self.writes)

    def test_require_every_ci_and_codeql_job(self):
        for repo, (_, _, required) in p.POLICIES.items():
            self.repo = repo
            for name in required:
                self.data = fixture(repo)
                checks = self.data[CHECKS]
                checks["check_runs"] = [c for c in checks["check_runs"] if c["name"] != name]
                checks["total_count"] -= 1
                with self.subTest(repo=repo, missing=name), self.assertRaises(p.Skip):
                    self.evaluate()
        self.assertFalse(self.writes)

    def test_dependabot_codeql_baseline(self):
        for repo, (_, _, required) in p.POLICIES.items():
            self.repo, self.data, self.writes = repo, fixture(repo), []
            head = self.data[CHECKS]
            old = head["check_runs"]
            base = [dict(c, head_sha=BASE) for c in old if c["name"].startswith("Analyze (")]
            self.data[CHECKS.replace(HEAD, BASE)] = dict(check_runs=base, total_count=len(base))
            active = [c for c in old if not c["name"].startswith("Analyze (")]
            active[-1].update(conclusion="neutral", output={"title": f"{len(base)} configurations not found"})
            head.update(check_runs=active, total_count=len(active))
            self.evaluate()
            self.assertEqual(len(self.writes), 1)
            self.writes.clear()
            for item, key, bad in [
                (base[0], "conclusion", "failure"), (base[0], "head_sha", HEAD),
                (base[0], "name", "Analyze (other)"), (base[0], "status", "queued"),
                (base[0]["app"], "id", 1), (active[-1]["app"], "id", 1),
                (active[-1]["output"], "title", "Analysis incomplete"),
                (active[0], "conclusion", "failure"),
            ]:
                previous, item[key] = item[key], bad
                with self.assertRaises(p.Skip):
                    self.evaluate()
                item[key] = previous
            self.assertFalse(self.writes)

    def test_exact_bytes(self):
        old = b'  <PackageReference Include="QRCoder" Version="1.10.1" />\n'
        new = old.replace(b"1.10.1", b"1.10.2")
        for value in (b"1.10.1", b"1.10.0", b"1.11.0", b"2.10.2", b"1.10.2-rc", b"1.10.02",
                      b"1.10.2.1", EVIL.encode()):
            with self.assertRaises(p.Skip):
                p.patch(old, new.replace(b"1.10.2", value), "QRCoder")
        for data in (new + new, new + EVIL.encode(), new.strip(), new.replace(b"QRCoder", b"NAudio")):
            with self.assertRaises(p.Skip):
                p.patch(old, data, "QRCoder")

    def test_pr_race(self):
        for change in ({"head": dict(self.data["/pulls/4"]["head"], sha=OLD)}, {"labels": [{"name": "hold"}]}):
            snapshots = iter([self.data["/pulls/4"], {**self.data["/pulls/4"], **change}])

            def racing_api(path, body=None):
                return next(snapshots) if path == "/pulls/4" else self.api(path, body)

            with self.assertRaises(p.Skip):
                p.evaluate(racing_api, self.repo, 1, BASE, 4, True, NOW)
        self.assertFalse(self.writes)
