## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues (`ZLiLiang/JiuMi-CaseBoard`) via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Default five canonical labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout (`GLOSSARY.md` and `docs/adr/` at the repo root). See `docs/agents/domain.md`.

## Git Branching & PR Policy

- **Protected branches**: `master` (release) and `dev` (integration) MUST NOT be pushed to directly. Direct pushes, force pushes, and branch deletion are blocked.
- **Development branch**: All changes MUST branch from the latest `dev` (`git fetch origin && git checkout -b <feat|fix|docs|chore>/<name> origin/dev`).
- **Day-to-day development flow**: Work branch → open a Pull Request targeting `dev`.
- **Release flow**: `master` ONLY accepts Pull Requests from `dev` (enforced by `.github/workflows/enforce-master-pr-from-dev.yml` and GitHub branch protection rules). Merge `dev -> master` with a merge commit so the two long-lived branches stay in sync.
- **Human-only merge boundary**: Agents are strictly limited to opening Pull Requests and returning the PR URL. **Only a human may merge PRs** — agents MUST NEVER execute `gh pr merge` or call any Merge API.
