# DevOps notes

## Branch protection

`protect-main.json` is the exported GitHub ruleset for `main`
(pull request required, approvals, required status check `build-test`).

GitHub Free does not enforce rulesets on private repositories, so the team
also follows these rules by agreement:
- No direct pushes to `main` or `develop`; all work goes through pull requests.
- Every PR is reviewed by a teammate and CI must be green before merge.

The merged pull requests in the repository history show this workflow in use.

## Rollback

See [rollback.md](rollback.md) for the local Docker Compose rollback and `/health` verification procedure.
