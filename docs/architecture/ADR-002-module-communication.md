# ADR-002: Module Communication

Status: Accepted for foundation; production durability deferred

Cross-module interactions use public Application contracts and integration events. The current event publisher is in-process and volatile, suitable only for local development and initial scaffolding. It does not persist messages or guarantee at-least-once delivery. A transactional outbox, idempotent consumers, and operational retry/dead-letter policy are required before financial workflows depend on asynchronous events in production.
