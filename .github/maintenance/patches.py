"""Narrow patch policy. Only the scheduled run on the current main SHA can merge."""
import base64
import datetime as dt
import http.client
import json
import os
import re

COMMON = {"audit", "review", "Analyze (actions)", "Analyze (csharp)", "Analyze (c-cpp)"}
POLICIES = {
    "CovERUshKA/VoxLane": ("VoxLane/VoxLane.csproj", "QRCoder",
                           COMMON | {"windows", "android", "Analyze (java-kotlin)", "Analyze (python)"}),
    "CovERUshKA/MixDeck": ("MixDeck/MixDeck.csproj", "NAudio", COMMON | {"build"}),
}


class Skip(Exception):
    """Expected policy refusal. Messages contain only trusted strings."""


def require(ok, reason):
    if not ok:
        raise Skip(reason)


def sha(value):
    require(re.fullmatch("[0-9a-f]{40}", value), "invalid SHA")
    return value


def bot(user):
    return user and user["id"] == 49699333 and user["login"] == "dependabot[bot]" and user["type"] == "Bot"


class GitHub:
    def __init__(self, repo, token):
        self.prefix = "/repos/" + repo
        self.headers = {"Authorization": "Bearer " + token, "User-Agent": "maintenance-patches",
                        "Accept": "application/vnd.github+json", "X-GitHub-Api-Version": "2022-11-28"}

    def __call__(self, path, body=None):
        # Never follow a redirect or a URL supplied by a PR or API response.
        conn = http.client.HTTPSConnection("api.github.com", timeout=15)
        try:
            headers = dict(self.headers, **{"Content-Type": "application/json"})
            conn.request("GET" if body is None else "PUT", self.prefix + path,
                         None if body is None else json.dumps(body), headers)
            response = conn.getresponse()
            if response.status != 200:
                raise RuntimeError(f"GitHub API returned {response.status}")
            require('rel="next"' not in response.getheader("Link", ""), "partial API result")
            return json.loads(response.read(8 * 1024 * 1024))
        finally:
            conn.close()


def project(api, commit, path):
    tree = api(f"/git/trees/{commit}?recursive=1")
    require(tree["truncated"] is False, "truncated tree")
    # Include executable bits, symlinks, gitlinks, and all other directory entries.
    entries = {item["path"]: (item["type"], item["mode"], item["sha"])
               for item in tree["tree"] if item["path"] != path.split("/")[0]}
    kind, mode, digest = entries.pop(path)
    require((kind, mode) == ("blob", "100644"), "project file type")
    blob = api("/git/blobs/" + sha(digest))
    require(blob["sha"] == digest and blob["encoding"] == "base64" and blob["size"] < 100_000,
            "unexpected blob")
    return entries, base64.b64decode(blob["content"])


def patch(before, after, package):
    component = rb"(0|[1-9][0-9]{0,8})"
    expression = (rb'(?m)^[ \t]*<PackageReference Include="' + re.escape(package.encode())
                  + rb'" Version="(' + rb"\.".join([component] * 3) + rb')" />\r?$')

    def version(data):
        matches = list(re.finditer(expression, data))
        require(len(matches) == 1, "unexpected PackageReference")
        return matches[0]

    old, new = version(before), version(after)
    require(old.group(2, 3) == new.group(2, 3) and int(new[4]) > int(old[4]), "not a patch increase")
    require(before[:old.start(4)] + new[4] + before[old.end(4):] == after, "other edits")
    return new[1].decode()


def checks(api, revision):
    result = api(f"/commits/{revision}/check-runs?filter=all&per_page=100")
    runs = result["check_runs"]
    require(result["total_count"] == len(runs) and all(r["head_sha"] == revision for r in runs),
            "partial or unrelated check results")
    return runs


def action(run):
    return run["app"]["slug"] == "github-actions" and run["app"]["id"] == 15368


def green(api, base, head, required):
    analyses = {job for job in required if job.startswith("Analyze (")}
    jobs = set()
    deferred = False
    for run in checks(api, head):
        require(run["status"] == "completed", "checks not complete")
        app, name = run["app"], run["name"]
        if action(run) and name == "Adjust Configuration" and run["conclusion"] == "skipped":
            continue
        if name == "CodeQL" and app["slug"] == "github-advanced-security" and app["id"] == 57789:
            # GitHub's default setup can omit every PR analysis for Dependabot.
            # Only the explicit missing-configuration result qualifies for the
            # identical-source baseline rule below. Other neutral results block.
            if run["conclusion"] == "neutral":
                require(run["output"]["title"] == f"{len(analyses)} configurations not found",
                        "unrecognized CodeQL result")
                deferred = True
            else:
                require(run["conclusion"] == "success", "CodeQL did not pass")
            continue
        require(run["conclusion"] == "success", "checks not green")
        require(action(run) and name in required | {"Adjust Configuration", "Analyze (python)"}, "unknown check")
        jobs.add(name)
    require(required - analyses <= jobs, "missing build, audit or dependency review")
    if deferred:
        # evaluate() has already proved all code and workflows are byte-identical.
        # Only the parent commit's package patch digit differs. Never inherit
        # dependency or build results. Reject partial PR or baseline scans.
        require(not jobs.intersection(analyses), "incomplete PR analysis")
        verified = set()
        for run in checks(api, base):
            if run["name"].startswith("Analyze ("):
                require(action(run) and run["status"] == "completed" and run["conclusion"] == "success",
                        "base CodeQL did not pass")
                verified.add(run["name"])
        require(analyses <= verified, "missing base CodeQL analyses")
    else:
        require(analyses <= jobs, "missing CodeQL analyses")
    combined = api(f"/commits/{head}/status?per_page=100")
    statuses = combined["statuses"]
    require(combined["sha"] == head and combined["total_count"] == len(statuses) and
            all(s["state"] == "success" for s in statuses), "commit statuses not green")


def inspect_pr(pr, number, repo, repo_id, base, cutoff):
    require(pr["number"] == number and bot(pr["user"]) and pr["state"] == "open" and
            pr["draft"] is False and pr["merged"] is False, "not an open Dependabot PR")
    for side in (pr["base"], pr["head"]):
        require(side["repo"]["full_name"] == repo and side["repo"]["id"] == repo_id, "wrong repository")
    require(pr["base"]["ref"] == "main" and pr["base"]["sha"] == base and
            re.fullmatch(r"dependabot/nuget/[a-zA-Z0-9._/-]+", pr["head"]["ref"]), "wrong branch")
    require(pr["mergeable"] is True and pr["mergeable_state"] == "clean", "not cleanly mergeable")
    require(dt.datetime.fromisoformat(pr["created_at"]) <= cutoff, "younger than 24 hours")
    require(all(label["name"].strip().casefold() != "hold" for label in pr["labels"]), "hold label")
    require(all(pr[k] == 1 for k in ("commits", "changed_files", "additions", "deletions")), "change scope")
    return sha(pr["head"]["sha"])


def evaluate(api, repo, repo_id, base, number, merge, now):
    path, package, jobs = POLICIES[repo]
    url = f"/pulls/{number}"
    cutoff = now - dt.timedelta(days=1)

    def read_pr():
        return inspect_pr(api(url), number, repo, repo_id, base, cutoff)

    head = read_pr()
    commit = api("/commits/" + head)
    require(commit["sha"] == head and [p["sha"] for p in commit["parents"]] == [base] and
            bot(commit["author"]) and commit["commit"]["verification"]["verified"] is True,
            "need one verified bot commit on current main")
    require(dt.datetime.fromisoformat(commit["commit"]["committer"]["date"]) <= cutoff,
            "latest commit younger than 24 hours")
    prior, before = project(api, base, path)
    proposed, after = project(api, head, path)
    require(prior == proposed, "another path changed")
    version = patch(before, after, package)
    green(api, base, head, jobs)
    reviews = api(url + "/reviews?per_page=100")
    require(all(r["state"] in {"APPROVED", "COMMENTED", "DISMISSED"} for r in reviews), "review veto")
    require(api("/git/ref/heads/main")["object"]["sha"] == base and read_pr() == head, "PR or main changed")
    if merge:
        result = api(url + "/merge", {"sha": head, "merge_method": "squash",
                                      "commit_title": f"Update {package} to {version}", "commit_message": ""})
        require(result["merged"] is True, "merge declined")
    print(f"#{number}: {'merged' if merge else 'would merge'} {package} {version}")


def main(env):
    repo, event = env["GITHUB_REPOSITORY"], env["GITHUB_EVENT_NAME"]
    require(repo in POLICIES and env["GITHUB_REF"] == "refs/heads/main" and
            event in {"schedule", "workflow_dispatch"}, "unsupported context")
    base = sha(env["GITHUB_SHA"])
    api = GitHub(repo, env["GH_TOKEN"])
    for item in api("/pulls?state=open&base=main&per_page=100"):
        if not bot(item["user"]):
            continue
        number = int(item["number"])
        try:
            evaluate(api, repo, int(env["GITHUB_REPOSITORY_ID"]), base, number,
                     event == "schedule", dt.datetime.now(dt.timezone.utc))
            if event == "schedule":
                break  # Only one update may be based on this main SHA.
        except Skip as exc:
            print(f"#{number}: skipped ({exc})")


if __name__ == "__main__":
    main(os.environ)
