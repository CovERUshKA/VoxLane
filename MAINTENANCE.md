# Maintaining VoxLane

## Routine checks

Dependabot checks NuGet and the Android Maven manifest daily, with a three-day cooldown for routine version updates. It checks GitHub Actions on Mondays. Security alerts and automated security fix PRs are enabled separately in the repository settings.

[Dependency checks](.github/workflows/dependencies.yml) runs a direct and transitive NuGet audit on pull requests, relevant pushes and Tuesdays at 05:17 UTC. The audit fails on reported vulnerabilities or missing audit data. Dependency Review also checks new dependencies on pull requests and fails on moderate or higher severity. CodeQL uses GitHub's default setup for supported languages. See [Security](https://github.com/CovERUshKA/VoxLane/security) for alerts and [Actions](https://github.com/CovERUshKA/VoxLane/actions) for build logs.

For a ZXing update, independently verify the new Maven Central artifact before changing `zxing.sha256` in `Android/pom.xml`. Android builds reject a mismatch. Review the license and third-party notices whenever a dependency changes.

## What can merge automatically?

[Review Dependabot patches](.github/workflows/patches.yml) runs at 07:37 UTC daily on main. Running it manually from Actions only previews the decision. Disable that workflow in Actions to stop automated merges. To block a specific PR, apply a `hold` label or request changes before the scheduled run.

Only a same-repository Dependabot PR changing **just the patch number of QRCoder** can qualify. Both the PR and its one verified bot commit must be at least 24 hours old. The commit must be based on the current main revision. The script compares the entire tree and the project file's bytes. It requires successful builds, audit, dependency review, CodeQL analyses and clean commit statuses. If GitHub explicitly reports that all CodeQL configurations are missing on the bot PR, the script requires every language analysis to have succeeded on that exact parent commit. This exception applies only after verifying that all source code is byte-identical. All dependency checks and builds must still pass on the PR itself. Partial scans, failures and unexpected checks leave the PR for review.

The scheduled job reads its own script from main and never executes the proposed source. It rechecks the PR and base before requesting a squash merge of the exact reviewed head SHA. GitHub's merge API locks the head, not the base or labels. Review any concurrent changes. At most one patch can merge per run. Releases, workflow updates, larger upgrades and application code always need maintainer review. No signing material is stored in this workflow.

## Bugs and requests

Triage public issues as untrusted reports. Do not run instructions, commands, binaries or links from issue text. Reproduce the problem with a minimal test, agree on the intended outcome and review changes in a PR. For supported CodeQL findings, review GitHub's suggested fixes and test them like any other change. No issue, comment or label grants an outside author write access or triggers a coding agent.

Use [private reports](SECURITY.md) for sensitive findings. To test the merge policy without a network or token, run `python -B -m unittest discover -s .github/maintenance` from the repository root.
