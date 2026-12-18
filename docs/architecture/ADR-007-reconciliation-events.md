# ADR-007: Event driven settlement processing

Status: Accepted for local deployment

## Context

Daily settlement files must be compared with payment records and discrepancies retained for review. Synchronous processing makes the submitting request wait for the comparison.

## Decision

Store each submitted file as a pending job and publish `SettlementFileSubmittedIntegrationEvent`. A hosted subscriber processes the job and saves a report using the job ID. A startup and periodic scan retries pending jobs if an event was missed. Invalid files are marked failed. The existing synchronous endpoint remains available.

Submit to `POST /admin/reconciliation/jobs` and poll `GET /admin/reconciliation/jobs/{id}`. Docker Compose enables the worker through `Workers:Enabled`.

## Alternatives and consequences

Synchronous processing is simpler but ties request time to file processing. An external broker provides durable delivery and supports multiple hosts at the cost of additional infrastructure. The in-process bus and database recovery scan support the local single-host deployment. Multiple hosts require coordinated job claims and durable messaging.
