# ADR-001: Modular Monolith with Clean Architecture per Module

Status: Accepted

Each business module is split into Domain, Application, and Infrastructure projects. Domain has no inward framework/module dependencies. Application depends on its Domain and public contracts; Infrastructure implements persistence and integrations. `PayLink.Api` is the sole host and composition root; no module owns an API project. This supports independently owned business boundaries while keeping deployment simple.
