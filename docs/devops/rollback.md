# Rollback Procedure (Local Docker Compose CD)

When a deployment on `main` fails post-deploy checks or introduces a regression, roll back to the previous working commit or Docker image and verify `/health`.

## Option 1: Roll back by Git commit (recommended)

1. Identify the last known-good commit on `main`:

   ```bash
   git log -n 5 --oneline
   ```

2. Create a revert branch and open a pull request to `main` (per [branch protection](README.md#branch-protection)):

   ```bash
   git checkout -b revert/bad-deploy
   git revert --no-edit <bad-commit-sha>
   git push -u origin revert/bad-deploy
   ```

   Once merged to `main`, `deploy-local` automatically redeploys and verifies `/health`. For immediate local recovery before the PR merges, check out the previous commit on the deployment host and run:

   ```bash
   git checkout <good-commit-sha>
   docker compose up -d --build --remove-orphans
   ```

## Option 2: Roll back to the previous `paylink-api:previous` image

The `deploy-local` job in [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml) tags the previous `paylink-api:latest` image as `paylink-api:previous` before deploying.

Restart the `api` service using the `previous` tag (or retag `paylink-api:previous` as `paylink-api:latest`):

```bash
docker tag paylink-api:previous paylink-api:latest
docker compose up -d --no-build api
```

## Post-Rollback Verification

1. Confirm all stack services (`sqlserver`, `db-init`, `mock-electroco`, `mock-aquaco`, `mock-topupnet`, `api`) are running or exited `0` (`db-init`):

   ```bash
   docker compose ps
   ```

2. Verify the API `/health` endpoint returns `"healthy"`:

   ```bash
   curl -fsS http://localhost:8080/health
   ```

   Expected output: `"healthy"` (HTTP `200`).
