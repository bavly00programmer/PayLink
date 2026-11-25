# PayLink – AI Prompt Log (Phase 1)

This document records the prompts, AI interactions, evaluations, and human verdicts throughout Phase 1 of the PayLink project, in accordance with Section 5 of the official Project Brief.

---

## 1. Phase 1 Prompt Log Summary Table

The table below follows the required schema from Section 5 of the project brief:  
`Date | Author | Stage | Tool and model | Prompt | Summary of answer | Verdict (accepted, fixed, rejected) and why`

| Date | Author | Stage | Tool and Model | Prompt | Summary of Answer | Verdict (accepted, fixed, rejected) and why |
|---|---|---|---|---|---|---|
| **2026-11-12** | Member 1 (Requirements Lead) | Requirements | ChatGPT (GPT-4o) | Structured prompt to analyze the student brief PDF and author Problem Summary, Stakeholders, and FR-1 to FR-14 with Gherkin acceptance criteria. | Provided Problem Summary, Stakeholder definitions, and 14 user stories with Given/When/Then scenarios. | **Accepted with minor fixes:** Story structures were clean, but AI assumed arbitrary transaction limits; revised prompt to strictly bind criteria to Section 2.6 limits (Basic 5,000 EGP / Verified 30,000 EGP). |
| **2026-11-15** | Member 2 (Architecture Lead) | Design (State Machine) | Claude 3.5 Sonnet | *"Generate a PlantUML state diagram for the payment lifecycle incorporating all states, transitions, and business rules from the assignment brief."* | Generated a state diagram containing `Initiated`, `FundsHeld`, `SentToBiller`, `Completed`, `Failed`, `Unknown`, and added a transition `Completed --> Refunded` to fulfill FR-27. | **Rejected and Fixed (AI Error #1):** The AI violated Section 2.5 of the brief, which defines `Completed` as an absorbing terminal state (only `Failed` transitions to `Refunded` upon hold release). I corrected the prompt with strict negative constraints forbidding transitions out of `Completed` and documented FR-27 as an external support dispute workflow (`REFUND_REQUEST`) instead. |
| **2026-11-17** | Member 2 (Architecture Lead) | Design (Database ERD) | Claude 3.5 Sonnet | *"Create a Mermaid ER diagram for the PayLink relational database schema supporting customers, wallets, and bill payments."* | Generated an initial 7-table schema (`USERS`, `WALLETS`, `BILLS`, `PAYMENTS`, `BILLERS`, `SERVICES`, `LOGS`). The `WALLETS` table had a single mutable `balance` column, and money fields used `FLOAT`. | **Rejected and Fixed (AI Error #2):** The AI missed two critical brief requirements: Section 3.4 mandates at least 10 tables, Section 2.3/2.6 explicitly requires double-entry ledger calculation (balances must never be directly overwritten), and money must use exact `DECIMAL` types. The first constrained revision was described as a 22-entity schema with `LEDGER_ENTRY`, `PAYMENT_HOLD`, and `DECIMAL(18,2)` precision; review later expanded the current ERD to 26 entities. |
| **2026-11-19** | Member 2 (Architecture Lead) | Design (Domain Model) | ChatGPT (GPT-4o) | Structured prompt to generate a comprehensive PlantUML Domain Class diagram covering all 6 core modules and applying GoF design patterns (Strategy, Adapter, State). | Generated domain class diagram with module packages (`Accounts and Identity`, `Accounts and Wallet`, `Biller Catalog`, `Biller Integration`, `Fees and Commissions`, `Notifications`, `Fraud Checks`, `Reconciliation`). | **Accepted:** Clean modular separation; properly declared interfaces (`IBillerAdapter`, `IFeeCalculationStrategy`, `IFraudCheckHandler`) and domain enums. |
| **2026-11-21** | Member 3 (DevOps Lead) | DevOps Foundation | GitHub Copilot | *"Write a multi-stage Dockerfile for .NET 10 Web API and a docker-compose.yml starting PostgreSQL 16 with a healthcheck and API on port 8080."* | Provided a multi-stage Dockerfile using `dotnet/sdk:10.0` and `aspnet:10.0`, plus `docker-compose.yml` with `pg_isready` healthcheck and environment connection strings. | **Accepted with minor fix:** Configuration was functional, but `Program.cs` had `app.UseHttpsRedirection()` enabled while container exposed plain HTTP on port 8080, causing connection warnings; adjusted app pipeline to run HTTP in container mode. |
| **2026-11-23** | Member 4 (Requirements & Product) | Requirements | Gemini 3.8 Flash | Structured prompt with role, context, constraints, and business rules to author missing user stories (FR-15 to FR-28) and 6 measurable NFRs. | Generated 14 user stories with detailed positive/negative Gherkin scenarios and a 6-NFR table with measurable metrics (100 tx/sec, 70% CI coverage, zero double charge). | **Accepted:** Accurately captured all Section 2.6 rules (40% commission, 10-minute velocity block, 3 notification retries, exact decimals) and matched existing domain terminology. |

---

## 2. Detailed Structured Prompts & Critique

The project brief requires structured prompts containing **Role, Context, Constraints, and Output Format**. Below are the complete specifications for the key prompts, highlighting the AI errors encountered and how they were resolved.

---

### Prompt Entry 1: Requirements Engineering (FR-1 to FR-14)
* **Author:** Member 1 (Requirements Lead)  
* **Date:** 2026-11-12  
* **Tool & Model:** ChatGPT (GPT-4o)  
* **Stage:** Requirements Engineering  

#### Structured Prompt:
```text
ROLE:
Act as a Senior Business Analyst and Requirements Engineer specializing in fintech and digital payments.

CONTEXT:
We are developing PayLink, an Egyptian utility bill-payment and digital wallet backend (similar to Fawry or Vodafone Cash).
Primary source of truth: Official PayLink Year Work Project Student Brief PDF.

TASK:
1. Write a Problem Summary in your own words.
2. Identify internal and external Stakeholders with their operational interests.
3. Author 14 User Stories for FR-1 through FR-14 using the format:
   As a [user/actor],
   I want [goal],
   So that [benefit].
4. Provide testable Acceptance Criteria using Gherkin:
   Given [precondition],
   When [action/event],
   Then [expected outcome].

CONSTRAINTS:
- Do not invent features outside the brief.
- Strictly adhere to Section 2.6 business rules (limits, fees, decimal precision).
- Cover positive paths, validation errors, and failure cases.
- Maintain original Must/Should/Could priorities.

OUTPUT FORMAT:
Professional Markdown ready for /docs/requirements.md.
```

#### AI Answer Summary:
Provided clear background, problem statements, stakeholder breakdowns, and 14 user stories with Gherkin scenarios covering registration, verification, wallet viewing, top-ups, catalog discovery, bill inquiry, payment, idempotency, and callbacks.

#### Critique & Verdict:
**Accepted with minor fixes.** The structure and Gherkin formatting were rigorous. However, the AI initially used placeholder monetary values (e.g., 10,000 EGP daily limit for all users). I corrected this by explicitly referencing Section 2.6 limits: 5,000 EGP for Basic and 30,000 EGP for Verified accounts.

---

### Prompt Entry 2: Payment Lifecycle State Diagram (AI Error #1 & Correction)
* **Author:** Member 2 (Architecture Lead)  
* **Date:** 2026-11-15  
* **Tool & Model:** Claude 3.5 Sonnet  
* **Stage:** Design (State Modeling)  

#### Initial Prompt (Failed):
```text
Act as a Software Architect. Generate a PlantUML state diagram for the PayLink payment lifecycle.
It must handle all payment transitions described in the brief, including biller timeouts, failures,
and support for customer refunds described in FR-27 ("A customer can request a refund of a completed payment").
```

#### AI Answer Summary:
The AI generated a state diagram where `Initiated` branched into `FundsHeld` or `Rejected`, `FundsHeld` moved to `SentToBiller`, which branched to `Completed`, `Failed`, or `Unknown`. To support FR-27, the AI added a direct transition:
```plantuml
Completed --> Refunded : Customer requests refund and support approves
```

#### Critique of AI Answer (What was wrong / risky):
> [!CAUTION]
> **Major State Machine Violation:**  
> Section 2.5 of the student brief strictly specifies:
> 1. `Completed`, `Rejected`, and `Refunded` are **final, absorbing states**.
> 2. The **only** transition to `Refunded` is from `Failed`: `Failed --> Refunded : Hold released to the wallet`.
> 3. Allowing `Completed --> Refunded` breaks financial transaction immutability. If a completed transaction transitions to refunded, audit logs and historical billing receipts would be invalidated.

#### Refined Prompt (Corrected):
```text
ROLE:
Senior Software Architect specializing in finite state machine (FSM) modeling for payment processing.

CONTEXT:
PayLink project brief Section 2.5 defines the exact payment lifecycle.
Permitted states: Initiated, FundsHeld, Rejected, SentToBiller, Completed, Failed, Unknown, Refunded.
Permitted transitions:
- Initiated -> FundsHeld (fraud checks pass & wallet has enough funds)
- Initiated -> Rejected (fraud check fails or funds insufficient)
- FundsHeld -> SentToBiller (request sent to biller)
- SentToBiller -> Completed (biller confirms)
- SentToBiller -> Failed (biller refuses)
- SentToBiller -> Unknown (no answer within 10s timeout)
- Unknown -> Completed (biller later confirms via retry/callback/settlement)
- Unknown -> Failed (biller later refuses or reconciliation finds no payment)
- Failed -> Refunded (hold released to wallet)

CONSTRAINTS:
- STRICT NEGATIVE CONSTRAINT: Under NO circumstances should there be an arrow leaving Completed, Rejected, or Refunded. They are strictly terminal.
- Do NOT add a transition from Completed to Refunded. FR-27 must be handled as a separate dispute entity (RefundRequest) with a compensating ledger entry, NOT a state change on the original payment.
- Add explanatory PlantUML notes documenting Unknown retry rules (1, 5, 15 min) and the FR-27 resolution.

OUTPUT FORMAT:
Clean PlantUML syntax enclosed in @startuml / @enduml.
```

#### Verdict:
**Fixed and Approved.** The second output generated [**`paylink-state-diagram-pay-statuses.puml`**](./design/paylink-state-diagram-pay-statuses.puml), which strictly adheres to Section 2.5 with comprehensive architectural notes resolving the FR-27 inconsistency.

---

### Prompt Entry 3: Relational Database ERD (AI Error #2 & Correction)
* **Author:** Member 2 (Architecture Lead)  
* **Date:** 2026-11-17  
* **Tool & Model:** Claude 3.5 Sonnet  
* **Stage:** Design (Data Architecture)  

#### Initial Prompt (Failed):
```text
Create a Mermaid erDiagram for the PayLink database.
Include users, wallets, payments, billers, and notifications.
```

#### AI Answer Summary:
Generated a simple 7-table schema (`USERS`, `WALLETS`, `BILLERS`, `SERVICES`, `PAYMENTS`, `NOTIFICATIONS`, `AUDIT_LOGS`).  
The `WALLETS` table was defined as:
```mermaid
WALLETS {
    string id PK
    string user_id FK
    float balance
}
```

#### Critique of AI Answer (What was wrong / risky):
> [!WARNING]
> **Violated Multiple Academic & Financial Requirements:**
> 1. **Table Count:** Section 3.4 mandates a relational database with **at least 10 tables**. A 7-table design would immediately lose marks.
> 2. **Ledger Principle Violated:** Section 2.3 explicitly mandates: *"A balance is the sum of its ledger entries; you never overwrite a balance directly."* The AI put a mutable `balance` column directly on the wallet.
> 3. **Floating Point Precision:** Section 2.6 states: *"All money uses exact decimal types, never floating point."* The AI used `float`, which introduces disastrous financial rounding errors (e.g. `0.1 + 0.2 = 0.30000000000000004`).
> 4. **Missing Key Entities:** Omitted holds (`PAYMENT_HOLD`), fee tiers (`FEE_TIER`), commissions (`COMMISSION`), and settlement reconciliation (`SETTLEMENT_FILE`, `RECONCILIATION_REPORT`).

#### Refined Prompt (Corrected):
```text
ROLE:
Principal Database Architect specializing in financial ledger systems and double-entry bookkeeping.

CONTEXT:
PayLink project brief Section 2.3, 2.6, and 3.4.

SYSTEM CONSTRAINTS:
1. Minimum 10 tables (target 15-22 tables for full domain coverage).
2. DOUBLE-ENTRY LEDGER: The WALLET table must NOT contain an independently mutable balance. Balances are derived from LEDGER_ENTRY rows. Include PAYMENT_HOLD for reserved funds.
3. FINANCIAL DATA TYPES: Every monetary column must be exact DECIMAL(18,2). Never use FLOAT or REAL.
4. REQUIRED MODULES TO MODEL:
   - Identity & Profiles: ApplicationUser, CustomerProfile, AgentProfile, IdentityUserRole, IdentityRole.
   - Wallets & Ledger: Wallet, LedgerEntry, WalletTopUp, PaymentHold.
   - Biller Catalog: Biller, BillerService, RequiredInputField.
   - Payment & Callback: BillInquiry, Payment, BillerCallback.
   - Fees & Commission: FeeRule, FeeTier, Commission.
   - Support & Dispute: RefundRequest, AuditLog.
   - Notifications: Notification.
   - Reconciliation: SettlementFile, SettlementRecord, ReconciliationReport, ReconciliationItem.

OUTPUT FORMAT:
Complete, valid Mermaid erDiagram syntax with entity relationships, primary keys (PK), foreign keys (FK), and attribute data types.
```

#### Verdict:
**Fixed and Approved.** The initial draft described 22 normalized entities; the reviewed final [**`Erd.mmd`**](./design/Erd.mmd) contains 26 entities, exact decimal attributes, proper foreign-key cardinalities, and complete double-entry ledger tracking.

---

### Prompt Entry 4: Domain Class Architecture & GoF Patterns
* **Author:** Member 2 (Architecture Lead)  
* **Date:** 2026-11-19  
* **Tool & Model:** ChatGPT (GPT-4o)  
* **Stage:** Architecture & Detailed Design  

#### Structured Prompt:
```text
ROLE:
Senior Software Architect and .NET / C# expert.

CONTEXT:
PayLink backend architecture in .NET 10.
Must implement at least 5 design patterns: Strategy (fees), Adapter & Factory (billers), State (payment lifecycle), Chain of Responsibility (fraud checks), Observer (notifications).

TASK:
Generate a comprehensive PlantUML class diagram representing the Domain layer of the PayLink Modular Monolith.

CONSTRAINTS:
- Organize classes into logical packages matching the 6 required modules + fraud/reconciliation.
- Declare abstract interfaces and concrete implementations for all patterns (e.g., IBillerAdapter, IFeeCalculationStrategy, IFraudCheckHandler).
- Include domain methods, properties, and enumerations (VerificationLevel, PaymentStatus, LedgerEntryType, NotificationChannel).

OUTPUT FORMAT:
PlantUML syntax starting with @startuml.
```

#### AI Answer Summary & Verdict:
**Accepted.** Produced [**`paylink-domain-class.puml`**](./design/paylink-domain-class.puml) with 540+ lines of clear class definitions, clean inheritance hierarchies, and distinct package boundaries.

---

### Prompt Entry 5: Docker & Container Orchestration
* **Author:** Member 3 (DevOps Lead)  
* **Date:** 2026-11-21  
* **Tool & Model:** GitHub Copilot  
* **Stage:** DevOps Foundation  

#### Structured Prompt:
```text
ROLE:
DevOps and Cloud Infrastructure Engineer.

CONTEXT:
.NET 10 Web API application located at src/PayLink.Api with solution PayLink.slnx and xUnit tests at tests/PayLink.Tests.
Target deployment: Local Docker Compose stack.

TASK:
1. Author a production-ready multi-stage Dockerfile that builds the .NET 10 Web API and produces an optimized runtime image.
2. Author a docker-compose.yml that starts PostgreSQL 16 (database 'paylink', user 'paylink') with a healthcheck, and runs the API container on port 8080 depending on the healthy database.

CONSTRAINTS:
- Use official Microsoft .NET 10 Docker images.
- Include proper non-root user or standardized ASPNETCORE_URLS=http://+:8080.
- Expose port 8080.
```

#### AI Answer Summary & Verdict:
**Accepted with minor fix.** Copilot provided the multi-stage build and compose file. We verified that the database healthcheck (`pg_isready -U paylink`) operated correctly. In the API code, we disabled HTTPS redirection when running inside the container environment to ensure smooth HTTP operation over port 8080.

---

### Prompt Entry 6: Requirements Completion (FR-15 to FR-28 & 6 NFRs)
* **Author:** Member 4 (Requirements & Product)  
* **Date:** 2026-11-23  
* **Tool & Model:** Gemini 3.8 Flash  
* **Stage:** Requirements Engineering  

#### Structured Prompt:
```text
ROLE:
Senior Fintech Requirements Analyst and QA Engineer.

CONTEXT:
Completing the PayLink Software Requirements Specification.
Primary reference: Student Brief Section 2.4, 2.6, 2.7, 3.2 (FR-15 to FR-28), and 3.3 (NFRs).
Existing codebase: docs/requirements.md (contains FR-1 to FR-14), docs/design/Erd.mmd, and docs/design/paylink-domain-class.puml.

TASK:
1. Write Agile User Stories and Gherkin acceptance criteria (Given/When/Then) for FR-15 through FR-28.
2. Formulate 6 measurable Non-Functional Requirements matching Section 3.3 (Correctness, Performance, Resilience, Modifiability, Auditability, Testability) with explicit numerical targets and verification methods.
3. Build a consolidated MoSCoW priority matrix.

CONSTRAINTS:
- Preserve official Must/Should/Could priorities.
- Integrate business rules: 40% agent commission, >5 tx in 60s velocity block, 10s biller timeout, 3 notification retries, exact decimal arithmetic.
- Cover positive paths and failure/edge cases.
- Maintain consistent entity terminology with the domain model.

OUTPUT FORMAT:
Markdown formatted for seamless insertion into docs/requirements.md.
```

#### AI Answer Summary & Verdict:
**Accepted.** The generated sections were complete, highly specific, correctly preserved all numerical constraints from the brief, and integrated directly into Section 3, 4, and 5 of [**`docs/requirements.md`**](./requirements.md).
