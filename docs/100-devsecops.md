# DevSecOps

This is the guide for the *DevSecOps* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

DevSecOps puts the security checks into every step, and has them run by themselves, rather than handing the finished system to a security team the week before it goes live. A person still decides what gets merged.

| Step | What this project has | Where |
|---|---|---|
| Write | The skill's rules, then a person reads the code. GitHub refuses a push with a key in it | [skills/add-a-trading-tool.md](../skills/add-a-trading-tool.md), [Build a tool](050-build-a-tool.md) |
| Test | Every push builds the code and runs every test against a real SQL Server, in about two minutes | [.github/workflows/build.yml](../.github/workflows/build.yml) |
| Check | Dependabot watches the packages, the build fails on a known vulnerability, and CodeQL reads the code for security bugs | [.github/dependabot.yml](../.github/dependabot.yml), [SECURITY.md](../SECURITY.md) |
| Deploy | Azure can deploy from GitHub with an identity, not a password | Below |
| Watch | The audit log and Grafana, the mini SIEM | [How we caught Nigel](090-mini-siem.md) |

The build that failed on a README change, and the fix 14 minutes later, is in [SECURITY.md](../SECURITY.md#example-a-vulnerable-package-december-2026).

CodeQL, secret scanning and Dependabot are free on public repositories. Private ones may need a paid GitHub plan.

## Deploy from GitHub

The [Azure guide](110-azure-deployment.md) deploys from your own machine, to keep it simple. For a real system, open the web app's **Deployment Center** in the Azure portal, choose **GitHub** with continuous deployment, and **User-assigned identity** for authentication. Azure writes a GitHub Actions workflow into your repository, and stores no password in GitHub: Azure trusts that one repository and branch.

That workflow is separate from the build, so it doesn't wait for the tests by itself. Make it wait for the build to pass before you turn it on.
