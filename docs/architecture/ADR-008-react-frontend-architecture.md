# ADR-008: React frontend architecture and API integration

Status: Accepted

## Context

PayLink needs a web frontend for its three primary personas—Customer, Agent, and Admin (plus Support operations)—to interact with the ASP.NET Core modular monolith (`PayLink.Api`). The backend uses ASP.NET Core Identity Bearer tokens, enforces `Idempotency-Key` headers on payment initiation, resolves certain biller payments asynchronously via `Biller Callback` (e.g., TopUpNet returning `Accepted`), dispatches `Notification` records with retry states, and defines dynamic `RequiredInputFields` per `Biller Service`.

## Decision

1. **Repository & Deployment Topology**:
   - Place the React application in `frontend/` inside the `PayLink` repository, with its own `Dockerfile` (multi-stage Node build + Nginx) wired into `docker-compose.yml`.
   - Route all API calls through a `/api` reverse proxy—Vite dev proxy in local development and Nginx `proxy_pass` to `http://api:8080` in Docker—keeping browser requests same-origin without requiring CORS configuration.

2. **Frontend Stack**:
   - Use **Vite + React + TypeScript + Tailwind CSS + TanStack Query**.
   - Enforce `GLOSSARY.md` domain terminology across TypeScript types, component names, and UI labels (e.g., *Biller*, *Biller Service*, *Customer Input*, *Bill Inquiry*, *Biller Outcome*, *Service Fee*, *Notification Status*).

3. **Personas & Role-Based Workspaces**:
   - Support Customer, Agent, and Admin/Support views in a single SPA with role-guarded routes driven by `GET /accounts/me`:
     - **Customer**: Wallet balance, ledger, simulated-card top-up, schema-driven Bill Inquiry & Payment, payment history/receipts, refund requests.
     - **Agent**: Customer cash top-up (`POST /agents/wallet-top-ups`), paying bills on behalf of customers, and agent payment/commission visibility.
     - **Admin / Support**: Biller & Biller Service catalog management, Service Fee rules & promotions, Customer verification/block/unblock & Agent creation, refund request approvals, and Reconciliation & Financial Analytics.

4. **Schema-Driven Forms & Idempotency**:
   - Render `Customer Input` fields dynamically from `BillerService.RequiredInputFields` rather than hardcoding biller-specific forms.
   - Generate one `Idempotency-Key` (UUID) per payment attempt, reuse it across retries on transient/network failures, and reset it only when starting a new payment or changing payment inputs.

5. **Async Outcome & Notification Visibility**:
   - Use TanStack Query short-polling on `GET /payments/{reference}` whenever a payment is in a non-terminal state (`Accepted` / pending callback resolution).
   - Extend `PayLink.Api` with missing read/list endpoints required by the UI (`GET /payments` history, `GET /admin/customers` lookup, and read-only `Notification` delivery status on payment details).

6. **Authentication & Session Lifecycle**:
   - Store the ASP.NET Core Identity Bearer `accessToken` in `sessionStorage` so sessions survive tab reloads while clearing on tab close; on `401` (since `PayLink.Api` has no token refresh endpoint), clear `sessionStorage` and redirect to login.

7. **Verification & CI**:
   - Require `tsc --noEmit`, ESLint, Vite production build, and Vitest + React Testing Library unit tests (covering schema-driven forms, idempotency-key reuse, and role-based routing) in `.github/workflows/ci.yml`.

## Alternatives and consequences

- **CORS vs. Reverse Proxy**: Configuring CORS on `PayLink.Api` would allow direct cross-origin requests, but a `/api` reverse proxy keeps dev and Docker topologies uniform and avoids preflight overhead.
- **Polling vs. SignalR/SSE**: Short-polling `GET /payments/{reference}` avoids adding WebSocket/SSE infrastructure to `PayLink.Api` for local deployment while keeping async `Biller Callback` resolution responsive in the UI; SignalR can replace polling later without changing domain contracts.
- **Backend Read Endpoints**: Keeping `PayLink.Api` untouched would force manual lookup by `Reference` or `CustomerId`; adding minimal read/list endpoints (`GET /payments`, `GET /admin/customers`, notification status) enables usable history and operations views while preserving module boundaries.
