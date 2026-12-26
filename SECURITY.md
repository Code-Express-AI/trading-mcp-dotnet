# Security

This is an educational project with invented data, not production software. Security problems still matter here, because people copy the code into their own projects.

## Reporting a vulnerability

Please report it privately, not in a public issue: on the repository's **Security** tab, choose **Report a vulnerability**. Only the maintainer sees the report.

## Supported versions

| Version | Branch | Security fixes |
|---------|--------|----------------|
| v2 | `main` | Yes |
| v1 (the code shown in videos 1–7, tag `v1-videos-1-7`) | `release/v1` | Real vulnerabilities only, until 28 Feb 2027 |

## How vulnerabilities are found

Several checks run without anyone having to remember them:

| Check | What it does | Where |
|-------|--------------|-------|
| Dependabot alerts and security updates | Raises an alert when a package has a known vulnerability, and opens a pull request with the fix. Each project's `packages.lock.json` lists the packages other packages pull in, so it can see those too | GitHub settings, default branch |
| Dependabot version updates | Opens one pull request a month with every package update, which CI tests before it's merged | [`.github/dependabot.yml`](.github/dependabot.yml) |
| Vulnerable package check | Fails the build if any package, including the ones other packages pull in, has a known vulnerability | Last step of [`.github/workflows/build.yml`](.github/workflows/build.yml) |
| Weekly check on v1 | Runs the same check on `release/v1` every Monday, because Dependabot only watches the default branch | [`.github/workflows/v1-vulnerabilities.yml`](.github/workflows/v1-vulnerabilities.yml) |
| Code scanning (CodeQL) | Looks for security bugs in the code itself, such as log forging | GitHub settings, default setup |
| Secret scanning and push protection | Refuses a push that contains a password, key or token | GitHub settings |

When a check fails, GitHub sends an email. To see the details:

```sh
gh run list                        # find the failed run
gh run view <run-id> --log-failed  # the failed step's output
```

## Example: a vulnerable package, December 2026

1. **10 Dec 2026, 15:34 UTC.** A commit that only changed the README started the build. Every test passed, but the last step, **Check for vulnerable packages**, failed, and GitHub sent an email.
2. **What it found.** `Microsoft.Bcl.Cryptography` 10.0.15, severity High: [CVE-2026-128145](https://github.com/advisories/GHSA-jhxf-6qff-p2jg), a .NET denial-of-service vulnerability. Microsoft published it on 8 December, and it reached GitHub's advisory list on the 10th, the day of the build. No project referenced the package directly. Other packages pulled it into `DataGenerator` and `McpServer`.
3. **15:48 UTC, the fix.** Commit `9b01a91` pinned the package to the fixed version, 10.0.16, with one line in each project file. The build went green.

The README change had nothing to do with it: the advisory had just reached GitHub's list, and the next build was the first to see it. A check that only ran when packages changed would have missed it.

Dependabot raised no alert that day: without lock files, it only saw the packages the project files name, not the ones they pull in. Each project now has a lock file, `packages.lock.json`, which lists every package.
