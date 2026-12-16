# PayLink – Software Requirements Specification
**Document:** Complete Software Requirements Specification (Phase 1 Deliverable)  
**Project:** PayLink – Bill Payment and Digital Wallet Backend  
**Authors:** Requirements & Product Lead (Member 1 & Member 4)  
**Scope:** Problem Summary, Stakeholders, FR-1 through FR-28 (28 User Stories with Acceptance Criteria), 6 Measurable Non-Functional Requirements, Consolidated Priority Matrix, Architecture & Tech Stack Declaration, Questions, Ambiguities & Decisions

---

# 1. Problem Summary

## 1.1 Background

PayLink is an Egyptian digital payment platform that allows customers to pay their utility bills through a digital wallet instead of visiting utility companies' offices.

Customers can use PayLink to pay for electricity, water, mobile top-ups, and internet services. The platform connects customers with different billers and processes payments through their wallet balances.

PayLink also supports agents operating through small shops with PayLink terminals. These agents can assist customers with payment-related transactions and earn commissions for eligible payments.

The business generates revenue through service fees charged on customer payments. It must also manage customer funds securely and ensure that transactions are processed accurately.

## 1.2 Problem Statement

Traditional bill payment methods may require customers to visit different utility offices or payment locations, which can be inconvenient and time-consuming.

PayLink aims to provide a unified payment platform that simplifies this process by allowing customers to pay multiple types of bills using a single digital wallet.

However, building this platform introduces several technical and business challenges:

- **Financial accuracy:** Every transaction must be handled correctly to prevent double charges and incorrect wallet balances.
- **Payment reliability:** The system must handle failed requests, timeouts, delayed confirmations, and asynchronous payment responses.
- **Wallet security:** Customer funds must be held safely during payment processing and released when a payment is confirmed as failed.
- **Biller integration:** Different utility companies use different communication protocols and response formats.
- **Transaction consistency:** Repeated requests must not result in multiple charges.
- **Scalability:** The system must support a large number of transactions, especially during high-demand periods.
- **Traceability:** Financial transactions must be recorded so that wallet movements can be tracked and reviewed.

## 1.3 Project Objectives

The main objectives of PayLink are:

1. Allow customers to register and manage digital wallet accounts.
2. Allow customers to view their available and held wallet balances.
3. Support wallet top-ups through simulated card payments and agent cash.
4. Allow customers to discover available billers and their required information.
5. Enable customers to inquire about bills and view the bill amount, service fee, and total payment.
6. Process payments securely through customer wallets.
7. Maintain accurate financial records through ledger entries.
8. Handle payment failures, duplicate requests, timeouts, and delayed confirmations.
9. Support the integration of different billers with different communication protocols.

## 1.4 Project Scope

The overall PayLink project includes:

- Customer and account management.
- Digital wallet management.
- Biller and service catalog management.
- Bill inquiry and payment processing.
- Payment lifecycle management.
- Biller integrations.
- Fees and commissions.
- Notifications.
- Fraud checks.
- Reconciliation.

This document defines the complete Phase 1 specification: problem summary, stakeholders, all 28 functional user stories (FR-1 through FR-28) with Gherkin acceptance criteria, 6 measurable non-functional requirements, prioritized matrix, declared technical architecture, and recorded design decisions.

---

# 2. Stakeholders

Stakeholders are individuals, organizations, or external parties that interact with PayLink or are affected by its operation.

## 2.1 Internal Stakeholders

### 1. PayLink Management
**Role:**
- Defines the business objectives of the platform.
- Determines the business direction and revenue model.
- Oversees the development and operation of PayLink.

**Interest:**
- Reliable payment processing.
- Customer satisfaction and trust.
- Financial accuracy.
- Supporting high transaction volumes.
- Expanding the platform to support additional billers.

### 2. System Administrators
**Role:**
- Manage billers and their services.
- Add new billers.
- Edit existing biller and service information.
- Enable or disable billers and services.

**Interest:**
- Accurate biller configuration.
- Easy management of available services.
- Preventing customers from using disabled services.

### 3. Customer Support Employees
**Role:**
- Assist customers with payment-related issues.
- Search for transactions using payment references.
- Review payment histories.

**Interest:**
- Access to accurate transaction information.
- Ability to investigate failed or delayed payments.
- Resolving customer complaints.

### 4. PayLink Engineering Team
**Role:**
- Design, develop, and maintain the backend system.
- Integrate the platform with billers.
- Ensure the correctness of payment processing.
- Maintain the system's technical infrastructure.

**Interest:**
- Maintainable and extensible architecture.
- Reliable system operation.
- Accurate financial processing.
- Effective testing and deployment.

## 2.2 External Stakeholders

### 5. Customers
**Role:**
- Register for PayLink accounts.
- Use digital wallets.
- Add money to their wallets.
- View wallet balances and transaction history.
- Browse available billers.
- Inquire about bills.
- Pay bills using their wallet balances.

**Interest:**
- Convenient bill payments.
- Accurate wallet balances.
- Secure transactions.
- Clear payment results.
- Avoiding duplicate charges.

### 6. Agents
**Role:**
- Operate through PayLink terminals at small shops.
- Provide cash-based wallet top-ups.
- Assist customers with payments.
- Earn commissions for eligible payments.

**Interest:**
- Accurate transaction processing.
- Correct wallet updates.
- Accurate commission calculations.
- Reliable payment services.

### 7. Biller Companies
**Role:**
- Issue bills to customers.
- Provide bill information where supported.
- Receive payments through PayLink integrations.
- Return payment confirmations or failures.

**Examples:**
- ElectroCo – Electricity bills.
- AquaCo – Water bills.
- TopUpNet – Mobile top-ups.
- NetCo – Internet bills.

**Interest:**
- Receiving accurate payments.
- Correct customer and bill information.
- Reliable communication with PayLink.
- Accurate payment records.

### 8. External Notification Providers
**Role:**
- Deliver SMS and push notifications to customers through their respective services.

**Interest:**
- Receiving valid notification requests.
- Reliable communication with PayLink.

### 9. Regulators and Oversight Bodies
**Role:**
- Represent the regulatory environment affecting companies that hold and process customer funds.

**Interest:**
- Financial accountability.
- Accurate transaction records.
- Protection of customer funds.
- Appropriate handling of payment transactions.

---

# 3. Functional Requirements – User Stories

The following requirements cover FR-1 through FR-14 from the official PayLink project brief.

Each requirement preserves its original ID and priority.

Acceptance criteria use the Given/When/Then format.

## 3.1 Customer and Account Management

### FR-1: Customer Registration

**Priority:** Must

**User Story:**

As a new customer,  
I want to register for a PayLink account,  
So that I can use the platform's digital wallet and bill payment services.

**Acceptance Criteria:**

**Scenario 1 – Successful registration**

- Given that a person has not registered for a PayLink account and provides the required registration information,
- When the person submits a valid registration request,
- Then the system creates a new customer account and assigns it the Basic verification level.

**Scenario 2 – Missing or invalid registration information**

- Given that a person submits registration information that is incomplete or invalid,
- When the registration request is submitted,
- Then the system rejects the request and does not create the customer account.

**Scenario 3 – Initial verification level**

- Given that a customer has successfully registered,
- When the customer's account is created,
- Then the customer's verification level must be Basic.

---

### FR-2: Upgrade Customer Verification Level

**Priority:** Should

**User Story:**

As a registered customer,  
I want my account to be upgraded to the Verified level,  
So that I can benefit from higher daily payment limits.

**Acceptance Criteria:**

**Scenario 1 – Successful verification upgrade**

- Given that a customer currently has the Basic verification level and satisfies the required verification process,
- When the verification upgrade is approved,
- Then the customer's verification level changes to Verified and the daily payment limit increases from 5,000 EGP to 30,000 EGP.

**Scenario 2 – Verification not approved**

- Given that a customer has the Basic verification level,
- When the verification upgrade is not approved,
- Then the customer's verification level remains Basic and the daily payment limit remains 5,000 EGP.

**Scenario 3 – Payment limit after verification**

- Given that a customer's account has been successfully upgraded to Verified,
- When the customer makes a payment,
- Then the system applies the Verified daily payment limit of 30,000 EGP instead of the Basic limit of 5,000 EGP.

---

## 3.2 Wallet Management

### FR-3: View Wallet Balance and Transaction History

**Priority:** Must

**User Story:**

As a registered customer,  
I want to view my wallet balance and transaction history,  
So that I can monitor my available funds, reserved funds, and previous transactions.

**Acceptance Criteria:**

**Scenario 1 – View wallet balances**

- Given that a customer has an existing PayLink wallet,
- When the customer requests their wallet information,
- Then the system displays the available balance and the held balance separately, in EGP.

**Scenario 2 – View transaction history**

- Given that a customer has previous wallet transactions,
- When the customer requests their transaction history,
- Then the system displays the customer's recorded transactions.

**Scenario 3 – Wallet without previous transactions**

- Given that a customer's wallet has no recorded transactions,
- When the customer requests their transaction history,
- Then the system returns an empty transaction history.

---

### FR-4: Wallet Top-Up

**Priority:** Must

**User Story:**

As a customer,  
I want to add money to my digital wallet through a simulated card payment or agent cash,  
So that I have sufficient funds to pay my bills.

**Acceptance Criteria:**

**Scenario 1 – Successful simulated card top-up**

- Given that a customer has an existing wallet,
- When the customer completes a successful simulated card top-up,
- Then the system credits the corresponding amount to the customer's available wallet balance.

**Scenario 2 – Successful agent cash top-up**

- Given that an agent accepts cash for a customer's wallet top-up,
- When the top-up transaction is successfully recorded,
- Then the system credits the corresponding amount to the customer's available wallet balance.

**Scenario 3 – Failed top-up**

- Given that a customer attempts to top up their wallet,
- When the top-up operation fails,
- Then the system must not credit the unsuccessful top-up amount to the customer's wallet.

---

### FR-5: Record Wallet Changes Through Ledger Entries

**Priority:** Must

**User Story:**

As the PayLink system,  
I want every wallet balance change to generate a ledger entry,  
So that all financial movements are recorded and wallet balances remain accurate and traceable.

**Acceptance Criteria:**

**Scenario 1 – Record a successful wallet top-up**

- Given that a customer's wallet receives a successful top-up,
- When the wallet balance is updated,
- Then the system creates a corresponding ledger entry recording the financial movement.

**Scenario 2 – Record a payment-related wallet movement**

- Given that a payment causes money to move between the available balance and held balance, or causes a final charge or release,
- When the financial movement takes place,
- Then the system records the corresponding movement in the ledger.

**Scenario 3 – Calculate wallet balances from the ledger**

- Given that a customer's wallet has one or more ledger entries,
- When the system calculates the wallet balances,
- Then the balances are derived from the ledger entries rather than being directly overwritten.

**Scenario 4 – Preserve financial records**

- Given that a wallet balance changes,
- When the operation is successfully recorded,
- Then the corresponding financial movement must remain represented in the ledger.

---

## 3.3 Biller Catalog Management

### FR-6: Manage Billers and Services

**Priority:** Must

**User Story:**

As a system administrator,  
I want to add, edit, and disable billers and their services,  
So that PayLink can manage the utility companies and services available on the platform.

**Acceptance Criteria:**

**Scenario 1 – Add a new biller**

- Given that an administrator has the required biller information,
- When the administrator submits a request to add a new biller,
- Then the system saves the biller information in the biller catalog.

**Scenario 2 – Add or edit a biller service**

- Given that a biller exists in the catalog,
- When an administrator adds or edits one of its services and saves the changes,
- Then the system stores the updated service information.

**Scenario 3 – Edit existing biller information**

- Given that a biller already exists in the catalog,
- When an administrator updates its information,
- Then the system saves the updated information.

**Scenario 4 – Disable a biller or service**

- Given that a biller or service is currently active,
- When an administrator disables it,
- Then the system changes its status to disabled.

---

### FR-7: View Available Billers and Required Input Fields

**Priority:** Must

**User Story:**

As a customer,  
I want to view the available billers and the information required by each one,  
So that I know what information I need before making a payment.

**Acceptance Criteria:**

**Scenario 1 – View available billers**

- Given that the biller catalog contains active billers and services,
- When a customer requests the available billers,
- Then the system displays the available billers and their associated services.

**Scenario 2 – View required input fields**

- Given that a customer selects a specific biller service,
- When the customer views its required information,
- Then the system displays the input fields required by that service.

**Scenario 3 – Different billers require different information**

- Given that different billers require different customer information,
- When a customer views their service requirements,
- Then the system displays the corresponding required fields for each selected service.

---

## 3.4 Bill Inquiry and Payment Processing

### FR-8: Perform Bill Inquiry

**Priority:** Must

**User Story:**

As a customer,  
I want to inquire about my bill before making a payment,  
So that I can know the bill amount, service fee, and total amount I need to pay.

**Acceptance Criteria:**

**Scenario 1 – Successful bill inquiry**

- Given that a customer selects a biller that supports live inquiry and provides the required information,
- When the customer submits a valid bill inquiry,
- Then the system requests the bill information from the biller and displays the bill amount.

**Scenario 2 – Display service fee and total amount**

- Given that the biller returns a valid bill amount,
- When the system calculates the applicable service fee,
- Then the system displays the bill amount, service fee, and total amount before the customer makes the payment.

**Scenario 3 – Electricity bill inquiry example**

- Given that a customer submits a valid electricity bill inquiry and ElectroCo returns a bill amount of 350.00 EGP,
- When the system applies the electricity service fee of 2.50 EGP,
- Then the system displays a bill amount of 350.00 EGP, a service fee of 2.50 EGP, and a total amount of 352.50 EGP.

**Scenario 4 – Required information is missing**

- Given that a customer has not provided all the required information for a bill inquiry,
- When the customer attempts to submit the inquiry,
- Then the system must not submit an incomplete inquiry to the biller.

**Note:** Service fees must follow the business rules specified in Section 2.6 of the assignment, including the applicable promotion rules. The detailed fee calculation requirement is FR-16, handled by Member 4.

---

### FR-9: Pay a Bill Using the Digital Wallet

**Priority:** Must

**User Story:**

As a customer,  
I want to pay my utility bills using my PayLink wallet,  
So that I can complete bill payments without visiting the biller's office.

**Acceptance Criteria:**

**Scenario 1 – Successful payment request**

- Given that a customer has a valid bill inquiry, sufficient available wallet funds, and passes the required fraud checks,
- When the customer submits a payment request,
- Then the system initiates the payment process using the customer's wallet.

**Scenario 2 – Insufficient wallet balance**

- Given that a customer's available wallet balance is insufficient to cover the total payment amount,
- When the customer submits the payment request,
- Then the system rejects the payment request because of insufficient funds.

**Scenario 3 – Payment exceeds the single-payment limit**

- Given that a customer attempts to make a payment below the minimum single-payment amount of 5 EGP or above the maximum single-payment amount of 10,000 EGP,
- When the customer submits the payment request,
- Then the system rejects the payment request.

**Scenario 4 – Payment exceeds the daily limit**

- Given that a customer has already reached their applicable daily payment limit,
- When the customer attempts to submit another payment that exceeds the remaining daily allowance,
- Then the system rejects the payment request.

**Scenario 5 – Account is blocked**

- Given that a customer's account is blocked,
- When the customer attempts to make a payment,
- Then the system rejects the payment request.

---

### FR-10: Idempotent Payment Requests

**Priority:** Must

**User Story:**

As a customer,  
I want repeated payment requests with the same idempotency key to return the original result,  
So that network delays or repeated submissions do not cause duplicate payments.

**Acceptance Criteria:**

**Scenario 1 – First payment request**

- Given that a customer submits a payment request with a new idempotency key,
- When the system receives and processes the request,
- Then the system processes it as a new payment request and associates the key with its result.

**Scenario 2 – Repeated payment request**

- Given that the system has already received a payment request with a specific idempotency key,
- When the same request is submitted again using the same idempotency key,
- Then the system returns the original payment result instead of creating another payment.

**Scenario 3 – Prevent duplicate financial charges**

- Given that a payment request has already been processed with a specific idempotency key,
- When the same request is submitted multiple times using that key,
- Then the system ensures that the customer is charged only once.

---

### FR-11: Enforce the Payment Lifecycle

**Priority:** Must

**User Story:**

As the PayLink system,  
I want every payment to follow the defined payment lifecycle,  
So that payment states remain consistent and invalid state transitions are prevented.

**Acceptance Criteria:**

**Scenario 1 – Initiated to FundsHeld**

- Given that a payment has the Initiated state,
- When fraud checks pass and the customer's wallet has sufficient funds,
- Then the payment transitions to FundsHeld.

**Scenario 2 – Initiated to Rejected**

- Given that a payment has the Initiated state,
- When fraud checks fail or the customer's wallet has insufficient funds,
- Then the payment transitions to Rejected.

**Scenario 3 – FundsHeld to SentToBiller**

- Given that a payment has the FundsHeld state,
- When the payment request is sent to the biller,
- Then the payment transitions to SentToBiller.

**Scenario 4 – SentToBiller to Completed**

- Given that a payment has the SentToBiller state,
- When the biller confirms that the payment was successful,
- Then the payment transitions to Completed.

**Scenario 5 – SentToBiller to Failed**

- Given that a payment has the SentToBiller state,
- When the biller refuses the payment,
- Then the payment transitions to Failed.

**Scenario 6 – SentToBiller to Unknown**

- Given that a payment has the SentToBiller state,
- When the biller does not respond within the configured timeout,
- Then the payment transitions to Unknown.

**Scenario 7 – Unknown to Completed**

- Given that a payment has the Unknown state,
- When a later biller confirmation is received through a callback, retry, or settlement file,
- Then the payment transitions to Completed.

**Scenario 8 – Unknown to Failed**

- Given that a payment has the Unknown state,
- When the biller later refuses the payment or reconciliation establishes that the payment was not received,
- Then the payment transitions to Failed.

**Scenario 9 – Failed to Refunded**

- Given that a payment has the Failed state,
- When the held funds are released back to the customer's wallet,
- Then the payment transitions to Refunded.

**Scenario 10 – Final payment states**

- Given that a payment has reached Completed, Rejected, or Refunded,
- When another state transition is attempted,
- Then the system must reject the invalid transition because these states are final.

**Scenario 11 – Unknown payment protection**

- Given that a payment has the Unknown state,
- When the biller's final outcome is not yet known,
- Then the system must not automatically refund the payment.

---

### FR-12: Hold Funds Before Calling the Biller

**Priority:** Must

**User Story:**

As the PayLink system,  
I want to hold the required payment amount before contacting the biller and release the funds if the payment fails,  
So that customer funds are protected during payment processing.

**Acceptance Criteria:**

**Scenario 1 – Hold funds before biller request**

- Given that a payment has passed the required fraud checks and the customer's available wallet balance is sufficient,
- When the payment processing begins,
- Then the system moves the total payment amount from the available balance to the held balance before sending the payment request to the biller.

**Scenario 2 – Payment succeeds**

- Given that the customer's funds have been held for a payment,
- When the biller confirms that the payment is successful,
- Then the system converts the held amount into a final wallet charge.

**Scenario 3 – Payment fails**

- Given that a customer's funds have been held for a payment,
- When the biller refuses the payment and the payment is confirmed as Failed,
- Then the system releases the held amount back to the customer's available wallet balance.

**Scenario 4 – Payment becomes Unknown**

- Given that a customer's funds have been held for a payment,
- When the biller does not respond within the timeout and the payment becomes Unknown,
- Then the system keeps the funds held until the payment outcome is known.

---

### FR-13: Handle Payment Timeouts and Retries

**Priority:** Must

**User Story:**

As the PayLink system,  
I want timed-out payments to become Unknown and be re-queried according to the defined retry schedule,  
So that delayed biller responses can be handled without incorrectly refunding customer funds.

**Acceptance Criteria:**

**Scenario 1 – Payment timeout**

- Given that a payment request has been sent to a live biller,
- When the biller does not respond within 10 seconds,
- Then the system changes the payment status to Unknown.

**Scenario 2 – Preserve held funds after timeout**

- Given that a payment has become Unknown because of a biller timeout,
- When the system updates the payment status,
- Then the customer's held funds remain reserved and are not automatically returned to the available balance.

**Scenario 3 – Retry an Unknown payment**

- Given that a payment has the Unknown state,
- When the configured retry schedule reaches the specified retry times,
- Then the system re-queries the payment up to three times, according to the specified schedule of 1, 5, and 15 minutes.

**Scenario 4 – Retry attempts are exhausted**

- Given that an Unknown payment has completed all three retry attempts without receiving a final outcome,
- When the final retry attempt is completed,
- Then the system stops the automatic retry attempts and leaves the payment awaiting reconciliation.

**Scenario 5 – Delayed biller confirmation**

- Given that a payment has the Unknown state,
- When a valid confirmation is received during the retry or reconciliation process,
- Then the system updates the payment according to the defined payment lifecycle.

---

### FR-14: Handle Asynchronous TopUpNet Callbacks

**Priority:** Must

**User Story:**

As the PayLink system,  
I want to receive and process asynchronous callbacks from TopUpNet while ignoring duplicate callbacks,  
So that mobile top-up payments are completed accurately without duplicate financial transactions.

**Acceptance Criteria:**

**Scenario 1 – Initial accepted response**

- Given that a mobile top-up payment request has been sent to TopUpNet,
- When TopUpNet returns an initial response indicating that the request has been accepted,
- Then the system records the accepted response and waits for the final callback before treating the payment as successful or failed.

**Scenario 2 – Successful callback**

- Given that a mobile top-up payment is awaiting a final callback,
- When TopUpNet sends a valid callback indicating success,
- Then the system updates the payment status to Completed according to the payment lifecycle.

**Scenario 3 – Failed callback**

- Given that a mobile top-up payment is awaiting a final callback,
- When TopUpNet sends a valid callback indicating failure,
- Then the system updates the payment status to Failed and releases the held funds according to the payment lifecycle.

**Scenario 4 – Duplicate callback**

- Given that the system has already processed a callback for a specific payment,
- When TopUpNet sends the same callback again,
- Then the system ignores the duplicate callback, does not complete or charge the payment again, and logs the duplicate callback.

---

## 3.4 Biller Integration & Multi-Protocol Adapters

### FR-15: Multi-Biller Integration Support

**Priority:** Must

**User Story:**

As the PayLink system,  
I want to support multiple biller integrations across different communication protocols and payload formats (including ElectroCo via REST/JSON, AquaCo via SOAP-style XML, and TopUpNet via asynchronous REST/JSON),  
So that customers can pay diverse utility providers through a consistent, unified payment interface while each biller's unique integration details remain fully encapsulated.

**Acceptance Criteria:**

**Scenario 1 – ElectroCo REST/JSON integration**

- Given that a customer initiates an inquiry or payment for an ElectroCo electricity bill with a valid meter number,
- When the Biller Integration module invokes the ElectroCo adapter,
- Then the request is transmitted as HTTP REST/JSON, completes within 1 second under normal conditions, and returns an immediate confirmation or rejection.

**Scenario 2 – AquaCo SOAP/XML integration**

- Given that a customer submits a payment for an AquaCo water bill,
- When the AquaCo adapter translates the payment request,
- Then the payload is formatted as SOAP-style XML over HTTP, handles response latencies between 2 to 4 seconds, and gracefully captures AquaCo-specific XML error codes and rejections (including rejecting payments exceeding the bill amount).

**Scenario 3 – TopUpNet asynchronous callback integration**

- Given that a mobile top-up request is dispatched to TopUpNet,
- When TopUpNet responds synchronously with HTTP 202 Accepted,
- Then the adapter keeps the payment in `SentToBiller` and registers an expectation for a subsequent asynchronous webhook callback before resolving to `Completed` or `Failed`.

**Scenario 4 – Protocol isolation and adapter extensibility (Adapter & Factory Pattern)**

- Given that a new biller or protocol is introduced (or an existing protocol version changes),
- When a developer implements the corresponding `IBillerAdapter`,
- Then no modifications are required in the core payment orchestration engine, wallet service, or fee calculation modules.

---

## 3.5 Fees, Promotions & Agent Commissions

### FR-16: Fee Calculation and Promotional Rules

**Priority:** Must

**User Story:**

As a customer or agent,  
I want transaction service fees to be computed accurately according to the utility category rules and waived during active promotional campaigns,  
So that I am charged predictable, correct amounts and can take advantage of marketing promotions.

**Acceptance Criteria:**

**Scenario 1 – Fixed fee for Electricity and Water**

- Given that a bill inquiry or payment is performed for Electricity (ElectroCo) or Water (AquaCo),
- When the fee calculation strategy evaluates the service fee,
- Then the service fee is exactly 2.50 EGP regardless of the bill amount.

**Scenario 2 – Percentage fee with floor for Mobile Top-Up**

- Given that a mobile top-up is requested for TopUpNet,
- When the fee calculation strategy evaluates the service fee,
- Then the fee is computed as 1.5% of the top-up amount, subject to a minimum floor of 1.00 EGP (e.g., 50.00 EGP yields 1.00 EGP fee; 200.00 EGP yields 3.00 EGP fee).

**Scenario 3 – Tiered fee for Internet**

- Given that an internet bill is processed for NetCo,
- When the fee calculation strategy evaluates the service fee,
- Then the service fee is 2.00 EGP for bill amounts up to and including 200.00 EGP, and 4.00 EGP for bill amounts strictly greater than 200.00 EGP.

**Scenario 4 – Active promotional fee waiver**

- Given that a promotional period is configured for a specific biller with a defined start and end date,
- When a bill inquiry or payment occurs within that active time window,
- Then the service fee is overridden to exactly 0.00 EGP.

**Scenario 5 – Exact decimal arithmetic**

- Given any fee calculation or balance movement,
- When calculations are performed across the system,
- Then all monetary amounts use exact decimal types (`decimal` in C#) and never floating-point types (`float` or `double`), preventing rounding drift.

---

### FR-17: Agent-Assisted Payments and Commission Crediting

**Priority:** Should

**User Story:**

As an authorized PayLink agent,  
I want to process bill payments on behalf of walk-in customers at my POS terminal and earn an automated commission on eligible payments,  
So that I can provide community cash payment services and generate shop revenue.

**Acceptance Criteria:**

**Scenario 1 – Payment performed by agent on behalf of customer**

- Given that an agent is logged in at a verified PayLink POS terminal and collects cash from a customer,
- When the agent submits the bill payment request specifying the customer's identifier and meter/account reference,
- Then the payment is initiated with the agent's identifier linked to the transaction.

**Scenario 2 – Commission calculation and ledger credit upon completion**

- Given that an agent-assisted payment completes successfully (`Completed` state),
- When the payment lifecycle transition is finalized,
- Then the system calculates an agent commission equal to exactly 40% of the customer service fee (e.g., 1.00 EGP on a 2.50 EGP fee) and automatically creates a ledger entry crediting the agent's digital wallet balance.

**Scenario 3 – Zero commission on failed, rejected, or promotional transactions**

- Given that an agent-assisted payment fails, times out, is rejected, or occurs under a zero-fee promotion,
- When the payment reaches its final state,
- Then no commission is credited to the agent's wallet, and an audit note records the reason.

---

## 3.6 Fraud Checks & Transaction Limits

### FR-18: Single-Payment and Daily Cumulative Limits

**Priority:** Must

**User Story:**

As the PayLink risk management subsystem,  
I want to validate every initiated payment against single-transaction boundaries and customer daily limits,  
So that unauthorized high-value drains and regulatory non-compliance are prevented before any funds are held.

**Acceptance Criteria:**

**Scenario 1 – Single payment below minimum or above maximum**

- Given that a customer initiates a bill payment with an amount strictly less than 5.00 EGP or strictly greater than 10,000.00 EGP,
- When the fraud validation chain evaluates the transaction,
- Then the payment is immediately transitioned to `Rejected` with an explicit reason indicating the valid single-payment range (5.00 EGP to 10,000.00 EGP), and no funds are held.

**Scenario 2 – Daily limit exceeded for Basic verification customer**

- Given that a customer with a Basic verification level has already paid 4,800.00 EGP today,
- When the customer initiates an additional payment of 300.00 EGP (bringing the daily total to 5,100.00 EGP),
- Then the system rejects the transaction with a message stating that the 5,000.00 EGP daily limit for Basic accounts has been exceeded.

**Scenario 3 – Daily limit enforcement for Verified customer**

- Given that a customer with a Verified account has completed payments within the day,
- When the customer initiates a payment that would cause their 24-hour total to exceed 30,000.00 EGP,
- Then the payment is rejected with an explicit notification indicating the 30,000.00 EGP daily threshold.

**Scenario 4 – Valid transaction within limits**

- Given that a customer initiates a payment satisfying both single and cumulative daily limits,
- When evaluated by the limits handler in the Chain of Responsibility,
- Then the check passes and control proceeds to wallet balance verification.

---

### FR-19: Velocity Abuse Protection

**Priority:** Should

**User Story:**

As the PayLink security and risk subsystem,  
I want to monitor transaction frequency and temporarily block accounts that initiate more than 5 payments in 60 seconds,  
So that automated bot attacks, credential stuffing, and runaway scripts are instantly neutralized.

**Acceptance Criteria:**

**Scenario 1 – Exceeding velocity threshold triggers 10-minute block**

- Given that an account has initiated 5 payment attempts within the last 60 seconds,
- When the customer or an automated script submits a 6th payment request within that same 60-second window,
- Then the system blocks the account for exactly 10 minutes (`BlockedUntil = Now + 10 minutes`), transitions the 6th payment to `Rejected`, logs a security alert, and dispatches a notification to the customer.

**Scenario 2 – Rejection during active velocity block**

- Given that an account is currently blocked under the 10-minute velocity cooldown,
- When any new payment attempt is received from that account,
- Then the request is rejected immediately at the API gateway / validation filter without querying the wallet or biller.

**Scenario 3 – Automatic unblock after cooldown expiration**

- Given that an account's 10-minute velocity block window has fully elapsed,
- When the customer submits a new payment request,
- Then the system permits the transaction to proceed through normal fraud checks.

---

## 3.7 Customer Support & Account Operations

### FR-20: Support Payment Search and Lifecycle Audit Trail

**Priority:** Must

**User Story:**

As a customer support representative,  
I want to search for any payment using its unique reference and view its complete lifecycle history, external biller references, and ledger entries,  
So that I can resolve customer inquiries and investigate disputed or delayed transactions effectively.

**Acceptance Criteria:**

**Scenario 1 – Successful payment lookup by reference**

- Given that a payment exists in the system with reference `PAY-20261125-98765`,
- When a support employee submits a search query for this reference,
- Then the system returns the full payment profile: customer details, biller service, amount, fee, current status, state transition timestamps, external biller references, associated ledger holds/charges, and delivery status of all SMS/push notifications.

**Scenario 2 – Payment not found**

- Given that a support employee enters an invalid or non-existent payment reference,
- When the search query is executed,
- Then the system returns an informative HTTP 404 error with a message indicating the reference was not found.

**Scenario 3 – Support query audit logging**

- Given that a support employee accesses a customer's payment details,
- When the record is retrieved,
- Then an audit log entry is written recording the support employee ID, timestamp, and target payment reference.

---

### FR-21: Manual Account Blocking and Unblocking

**Priority:** Should

**User Story:**

As a customer support supervisor or compliance officer,  
I want to manually block or unblock customer or agent accounts with a mandatory audit justification,  
So that compromised accounts can be immediately contained and legitimate customers can be restored after investigation.

**Acceptance Criteria:**

**Scenario 1 – Manually blocking an active account**

- Given an active customer or agent account,
- When an authorized support employee submits a block command providing a mandatory non-empty justification string,
- Then the account's `IsBlocked` flag is set to `true`, existing held funds remain secure, any new transaction initiation is blocked, and an audit record is created capturing the employee ID, timestamp, and justification.

**Scenario 2 – Manually unblocking a blocked account**

- Given a currently blocked account,
- When an authorized support employee submits an unblock command with an approved justification,
- Then the account's `IsBlocked` flag is set to `false`, normal transaction privileges are restored, and an audit record is written.

**Scenario 3 – Rejection of block/unblock without justification**

- Given a request to block or unblock an account,
- When the support employee omits the reason or provides blank text,
- Then the request is rejected with a validation error, and the account status remains unchanged.

---

## 3.8 Customer Notifications & Delivery Resilience

### FR-22: Omnichannel Outcome Notifications (SMS & Push)

**Priority:** Must

**User Story:**

As a customer,  
I want to receive an SMS and a mobile push notification whenever my bill payment completes or fails,  
So that I have prompt confirmation of payment or immediate clarity on why the transaction did not succeed.

**Acceptance Criteria:**

**Scenario 1 – Notification upon payment completion**

- Given that a payment successfully transitions to `Completed`,
- When the payment orchestrator publishes the completion event,
- Then the Notification Service formats and dispatches both an SMS and a push notification containing the biller name, amount paid, service fee, and unique payment receipt reference.

**Scenario 2 – Notification upon payment failure**

- Given that a payment transitions to `Failed` (e.g., biller refusal, invalid meter, or reconciliation mismatch),
- When the payment failure is finalized,
- Then the Notification Service dispatches an SMS and push notification explaining the failure reason and confirming that held funds have been released back to the wallet.

**Scenario 3 – Decoupled delivery resilience (Hard Case #5)**

- Given that the SMS gateway or push service provider is down or unresponsive,
- When a payment completes or fails,
- Then the core financial transaction still completes successfully and the ledger balance is unchanged; notification failures are handled asynchronously without aborting or rolling back the payment.

---

### FR-23: Notification Retry Policy and Undelivered Marking

**Priority:** Should

**User Story:**

As the PayLink notification subsystem,  
I want to retry transient SMS and push delivery failures up to 3 times before marking them as undelivered,  
So that temporary network drops or gateway throttling do not permanently prevent receipt delivery.

**Acceptance Criteria:**

**Scenario 1 – Automatic retry on transient provider failure**

- Given that a dispatched SMS or push notification fails due to a network timeout or provider 5xx response,
- When the failure is detected,
- Then the notification status is set to `PendingRetry`, and the system schedules an automated retry up to a maximum of 3 attempts.

**Scenario 2 – Delivery success on retry**

- Given a notification in `PendingRetry` status,
- When a subsequent retry attempt succeeds,
- Then the notification status is updated to `Sent` with the delivery timestamp and attempt count recorded.

**Scenario 3 – Exhaustion of retries marked Undelivered**

- Given that a notification has failed 3 consecutive delivery attempts,
- When the 3rd retry attempt fails,
- Then the notification status is permanently updated to `Undelivered`, an alert log is emitted for operations, and no further retries are scheduled.

---

## 3.9 System Administration & Dynamic Configuration

### FR-24: Dynamic Fee and Limit Configuration Without Redeployment

**Priority:** Should

**User Story:**

As a system administrator,  
I want to update fee calculation parameters, promotional dates, and transaction limits dynamically through database configuration or admin APIs,  
So that commercial campaigns and limit updates can take effect immediately without recompiling or redeploying backend services.

**Acceptance Criteria:**

**Scenario 1 – Dynamic modification of fee rules**

- Given that an administrator updates the electricity fixed fee from 2.50 EGP to 3.00 EGP via the configuration service,
- When subsequent bill inquiries and payments are executed,
- Then the new fee value is applied immediately without restarting the application container.

**Scenario 2 – Dynamic configuration of promotional campaigns**

- Given that an administrator creates a promotional rule setting the service fee to 0.00 EGP for AquaCo between two specified timestamps,
- When inquiries and payments occur within that active window,
- Then the system dynamically applies the promotional zero fee without server restarts.

**Scenario 3 – Configuration audit logging**

- Given an administrative update to fees or limits,
- When the change is persisted,
- Then the previous value, new value, administrator user ID, and timestamp are written to the immutable audit log.

---

### FR-28: Admin Financial Analytics and Operational Totals

**Priority:** Could

**User Story:**

As a system administrator or financial manager,  
I want to view daily aggregated totals of payments processed, fees earned, commissions paid, and failure rates per biller,  
So that I can monitor platform revenue, agent payouts, and operational biller reliability from a centralized management view.

**Acceptance Criteria:**

**Scenario 1 – Aggregated daily financial totals**

- Given completed transactions across multiple billers on a given business day,
- When an administrator queries daily totals for that date,
- Then the system returns the total count of payments, gross payment volume in EGP, net fee revenue collected, and total commissions credited to agents.

**Scenario 2 – Per-biller failure analytics**

- Given that transactions for one or more billers experienced failures, timeouts, or rejections,
- When the administrator views the daily report,
- Then failures are grouped by biller and error category (e.g., timeouts, biller refusals, format errors) to highlight degrading external integrations.

**Scenario 3 – Date range filtering**

- Given a historical date range,
- When the administrator requests aggregated analytics,
- Then the system computes and presents the consolidated metrics across the selected window.

---

## 3.10 Financial Audit, Reconciliation & Post-Payment Operations

### FR-25: Immutable Financial and Operational Audit Logging

**Priority:** Must

**User Story:**

As a compliance auditor or security officer,  
I want every money movement and administrative action recorded in an immutable, append-only audit log,  
So that PayLink maintains total financial transparency and satisfies central bank and regulatory audit requirements.

**Acceptance Criteria:**

**Scenario 1 – Audit logging for every balance change**

- Given any ledger movement (top-up, hold reservation, hold release, fee collection, commission credit, or refund),
- When the ledger entry is committed,
- Then a corresponding audit log record is created in the same database transaction capturing the actor ID, timestamp, wallet ID, amount, entry type, before/after balance snapshot, and originating payment reference.

**Scenario 2 – Audit logging for administrative actions**

- Given an administrator creating a biller, modifying a fee rule, or a support agent blocking an account,
- When the action executes,
- Then an audit log record is stored containing the admin user ID, action type, target entity ID, changed attributes, and timestamp.

**Scenario 3 – Strict append-only immutability**

- Given the audit log storage table,
- When any user or API client attempts to perform an `UPDATE` or `DELETE` on audit records,
- Then the operation is strictly forbidden at both application and database permission levels.

---

### FR-26: Daily Settlement File Reconciliation and Discrepancy Reporting

**Priority:** Should

**User Story:**

As a financial operations specialist,  
I want the system to parse nightly biller settlement files, reconcile them automatically against PayLink's internal transaction records, and produce an exception report,  
So that discrepancies between internal records and external biller statements are promptly detected and resolved.

**Acceptance Criteria:**

**Scenario 1 – Automated settlement file ingestion**

- Given that a biller provides a daily settlement file (e.g., NetCo batch CSV or ElectroCo settlement file),
- When the Reconciliation Service processes the file,
- Then each settlement record is parsed and matched against internal payments using the unique external payment reference.

**Scenario 2 – Detection of missing or mismatched records (Hard Case #7)**

- Given a situation where the settlement file lists a payment that PayLink marked as `Failed` (or lists a payment that is completely absent in internal records),
- When reconciliation executes,
- Then the item is flagged as a `Discrepancy` in the `RECONCILIATION_REPORT` with status `RequiresSupportReview` and is excluded from automatic closure.

**Scenario 3 – Production of reconciliation summary report**

- Given completion of a daily reconciliation run,
- When the report is generated,
- Then it outputs total settled transactions, total settled monetary volume, matched transaction count, and a categorized list of all discrepancies.

---

### FR-27: Customer Dispute Refund for Completed Payments

**Priority:** Could

**User Story:**

As a customer who completed a bill payment that was subsequently disputed with the utility provider,  
I want to submit a formal refund request through customer support,  
So that after manual verification and support approval, my wallet can be credited without compromising core payment state machine integrity.

**Acceptance Criteria:**

**Scenario 1 – Submitting a refund request for a completed payment**

- Given that a payment is in the `Completed` state and the customer provides proof of a billing dispute,
- When the customer submits a refund request via customer support,
- Then a `REFUND_REQUEST` record is created in `PendingApproval` status referencing the original payment, customer ID, requested amount, and customer dispute reason.

**Scenario 2 – Support approval of disputed refund**

- Given a pending `REFUND_REQUEST`,
- When an authorized support employee approves the refund with a documented rationale,
- Then:
  1. The refund request status transitions to `Approved`.
  2. A new ledger entry is posted crediting the customer's available wallet balance.
  3. An audit log entry is written recording the approving employee, timestamp, and amount refunded.
  4. The customer receives an SMS and push notification confirming the refund credit.
  5. The original payment status remains `Completed` (preserving payment lifecycle immutability as resolved in Section 9).

**Scenario 3 – Support rejection of disputed refund**

- Given a pending `REFUND_REQUEST`,
- When a support employee rejects the request with a mandatory explanation,
- Then the request status is updated to `Rejected`, no funds are moved, and the customer is notified of the rejection rationale.

---

# 4. Non-Functional Requirements (NFRs)

The following six measurable non-functional requirements define the architectural quality attributes of PayLink. Each requirement specifies an unambiguous metric and verification method.

| ID | Quality Attribute | Requirement Specification & Metric Target | Verification Method |
|---|---|---|---|
| **NFR-1** | **Correctness (Financial)** | **Zero double charges and zero negative balances:** Under concurrent identical requests and race-condition simulations, the system must produce exactly one charge and never permit an available balance to drop below 0.00 EGP. | Automated concurrency integration tests simulating simultaneous payments and idempotent retries against a SQL Server test database. |
| **NFR-2** | **Performance & Throughput** | **100 payments per second sustained for 1 minute:** The API and database must sustain a sustained throughput of 100 successful payment workflows per second for 60 consecutive seconds with a p95 response time under 500 ms against mock billers. | Load testing tool (k6 or NBomber) executed against the Docker Compose stack. |
| **NFR-3** | **Resilience & Fault Isolation** | **Biller fault isolation:** An outage, slow response (up to 10s timeout), or failure of one biller (e.g., AquaCo down) must not degrade throughput, increase latency, or block payment processing for other healthy billers (e.g., ElectroCo). | Fault-injection integration tests simulating simulated timeouts and HTTP 500 errors on mock biller endpoints. |
| **NFR-4** | **Modifiability & Extensibility** | **Zero-impact biller addition:** Adding a new biller or updating an existing protocol adapter (such as the ElectroCo API v2 change) must touch strictly the Biller Integration module and configuration files, requiring zero changes in core payment, wallet, or ledger code. | Git diff analysis and architectural dependency rules verification in CI. |
| **NFR-5** | **Auditability & Traceability** | **100% financial and administrative audit coverage:** Exactly 100% of wallet balance modifications and administrative state changes must generate an immutable audit log record containing who, when, what, before/after values, and why. | Database trigger / event assertion tests verifying that no ledger entry exists without an accompanying audit record. |
| **NFR-6** | **Testability & Code Quality** | **At least 70% line coverage on domain logic:** Once domain logic, payment state transitions, and business rule services are implemented, the project targets a strict line coverage threshold of $\ge$70%. | Collect coverage with `coverlet.collector` and configure the GitHub Actions workflow to fail below the threshold when domain logic is introduced. The current Phase 1 scaffold runs formatting, build, tests, and Docker image build; it does not yet collect or enforce coverage. |

---

# 5. Consolidated Requirements Priority Matrix

The table below consolidates all 28 Functional Requirements and 6 Non-Functional Requirements, classified under the MoSCoW prioritization scheme.

| ID | Requirement Title | Category | Priority | Module Ownership |
|---|---|---|---|---|
| **FR-1** | Customer Registration | Account Management | **Must** | Accounts and Wallet |
| **FR-2** | Customer Verification Level Upgrade | Account Management | **Should** | Accounts and Wallet |
| **FR-3** | View Wallet Balances & History | Wallet Management | **Must** | Accounts and Wallet |
| **FR-4** | Wallet Top-Up (Simulated Card / Cash) | Wallet Management | **Must** | Accounts and Wallet |
| **FR-5** | Ledger-Computed Balances | Wallet Management | **Must** | Accounts and Wallet |
| **FR-6** | Admin Manage Billers & Services | Catalog Management | **Must** | Biller Catalog |
| **FR-7** | Browse Billers & Input Requirements | Catalog Management | **Must** | Biller Catalog |
| **FR-8** | Bill Inquiry (Amount, Fee, Total) | Payment Processing | **Must** | Biller Catalog / Payment |
| **FR-9** | Pay Bill from Digital Wallet | Payment Processing | **Must** | Payment Processing |
| **FR-10** | Idempotency Key Duplicate Prevention | Payment Processing | **Must** | Payment Processing |
| **FR-11** | Strict Payment State Lifecycle | Payment Processing | **Must** | Payment Processing |
| **FR-12** | Fund Hold Reservation & Auto-Release | Payment Processing | **Must** | Payment / Accounts |
| **FR-13** | Timeout to Unknown & 3-Tier Retries | Payment Processing | **Must** | Biller Integration |
| **FR-14** | Asynchronous TopUpNet Callbacks | Payment Processing | **Must** | Biller Integration |
| **FR-15** | Multi-Biller Protocols (REST, SOAP, Async) | Biller Integration | **Must** | Biller Integration |
| **FR-16** | Category Fees & Promotion Waivers | Fees & Commissions | **Must** | Fees and Commissions |
| **FR-17** | Agent Assisted Payments & Commission | Fees & Commissions | **Should** | Fees / Accounts |
| **FR-18** | Single (5-10k) & Daily (5k/30k) Limits | Fraud Checks | **Must** | Fraud Checks |
| **FR-19** | Velocity Abuse Block (5 in 60s $\rightarrow$ 10m) | Fraud Checks | **Should** | Fraud Checks |
| **FR-20** | Support Payment Search & History | Support Operations | **Must** | Support / Audit |
| **FR-21** | Support Account Lock / Unlock | Support Operations | **Should** | Accounts and Identity |
| **FR-22** | Customer SMS & Push Outcome Notices | Notifications | **Must** | Notifications |
| **FR-23** | Notification Retry (3 attempts $\rightarrow$ Undelivered) | Notifications | **Should** | Notifications |
| **FR-24** | Dynamic Configuration (No Redeploy) | Administration | **Should** | Configuration / Core |
| **FR-25** | Immutable Audit Log for Money & Admin | Compliance & Audit | **Must** | Audit & Compliance |
| **FR-26** | Daily Settlement Reconciliation Report | Reconciliation | **Should** | Reconciliation |
| **FR-27** | Customer Dispute Refund for Completed | Dispute Management | **Could** | Support / Accounts |
| **FR-28** | Admin Analytics & Failure Dashboard | Administration | **Could** | Administration |
| **NFR-1** | Financial Correctness & Zero Double Charge | Quality Attribute | **Must** | Cross-Cutting |
| **NFR-2** | 100 payments/sec Sustained Performance | Quality Attribute | **Must** | Cross-Cutting |
| **NFR-3** | Biller Fault Isolation & Resilience | Quality Attribute | **Must** | Biller Integration |
| **NFR-4** | Zero-Impact Biller Modifiability | Quality Attribute | **Must** | Biller Integration |
| **NFR-5** | 100% Auditability of Movements | Quality Attribute | **Must** | Audit & Ledger |
| **NFR-6** | $\ge$70% Domain Logic Line Coverage | Quality Attribute | **Must** | Cross-Cutting / CI |

---

# 6. Technical Stack & Architectural Decisions Declaration

In compliance with Phase 1 Section 3.4 requirements, the technical foundation of PayLink is declared and fixed as follows:

1. **Programming Language & Runtime:**
   - **.NET 10 (C# 14)** utilizing ASP.NET Core Web API with nullable reference types and minimal API routing.
2. **Persistence & Database Engine:**
   - **SQL Server 2022** (Relational Database) with Entity Framework Core migrations tracked in version control. Schema satisfies $\ge$10 relational tables (modeled in `docs/design/Erd.mmd`).
3. **Core Architectural Style:**
   - **Modular Monolith** organized with clean, hexagonal architecture seams separating Domain, Application, Infrastructure, and API layers.
   - Modules (Accounts (Identity & Wallet), Biller Catalog, Payment Processing, Biller Integration, Fees & Commissions, Fraud Checks, Notifications, Reconciliation, Audit) maintain strict public interfaces.
   - In Phase 2, Notifications and Reconciliation will evolve to asynchronous, event-driven integration over a message broker (RabbitMQ or in-memory channel abstraction) with an accompanying Architecture Decision Record (ADR).
4. **API & Interface Protocols:**
   - RESTful JSON endpoints documented using OpenAPI / Swagger specifications.
   - Dedicated webhook callback endpoint for asynchronous biller events.
5. **Containerization & CI/CD:**
   - Multi-stage Docker containerization (`Dockerfile`).
   - `docker-compose.yml` orchestrating SQL Server database and PayLink API.
   - GitHub Actions workflow (`.github/workflows/ci.yml`) currently enforcing automated build, format verification, unit tests, and Docker image build. Coverage reporting and the NFR-6 threshold will be added when domain logic is introduced.

---

# 7. Confirmed Business Rules

The following quantitative parameters are derived directly from Section 2.6 of the student brief and are enforced across all modules:

| Rule Category | Applied Value | Enforced By |
|---|---|---|
| **Basic Daily Limit** | 5,000.00 EGP per calendar day | Fraud Check Service |
| **Verified Daily Limit** | 30,000.00 EGP per calendar day | Fraud Check Service |
| **Single Payment Boundaries** | Minimum: 5.00 EGP; Maximum: 10,000.00 EGP | Fraud Check Service |
| **Electricity & Water Fee** | Fixed 2.50 EGP per payment | Fee Strategy |
| **Mobile Top-Up Fee** | 1.5% of payment amount, with a minimum floor of 1.00 EGP | Fee Strategy |
| **Internet Fee** | Tiered: 2.00 EGP for amounts $\le$ 200.00 EGP; 4.00 EGP for amounts > 200.00 EGP | Fee Strategy |
| **Promotional Campaign Fee** | 0.00 EGP during configured active dates for specified biller | Fee Strategy |
| **Agent Commission** | 40% of customer service fee credited to agent wallet on `Completed` | Commission Service |
| **Velocity Block Threshold** | >5 payment attempts within 60 seconds triggers a 10-minute temporary block | Velocity Handler |
| **Biller Response Timeout** | 10 seconds for synchronous live billers; transitions to `Unknown` | Biller Adapter |
| **Payment Retry Intervals** | Up to 3 re-queries at 1, 5, and 15 minutes before awaiting reconciliation | Retry Command Worker |
| **Notification Retries** | Up to 3 delivery attempts; marked `Undelivered` upon 3rd failure | Notification Service |
| **Monetary Precision** | Exact decimal types (`decimal`), zero floating-point arithmetic | Core Domain Entities |

---

# 8. Questions, Ambiguities, and Architectural Decisions

During the requirements engineering phase, the engineering team identified several ambiguities in the brief. The following table records each identified question and the architectural decision adopted for Phase 1 and Phase 2.

| ID | Topic | Question / Ambiguity | Agreed Decision & Implementation Strategy |
|---|---|---|---|
| **Q-01** | Account Registration | Which fields are mandatory for customer registration? | **Decision:** Full Name, Phone Number (Egyptian 11-digit mobile), Email, and Password. Phone number serves as unique identifier. |
| **Q-02** | Initial Verification | Does registration automatically confer Basic status? | **Decision:** Yes. Successful customer registration automatically creates a Customer Profile with `VerificationLevel.Basic`. |
| **Q-03** | Verification Upgrade | How does an account become Verified? | **Decision:** Upgrades are performed by customer support or simulated national ID verification, elevating limits to 30,000.00 EGP. |
| **Q-04** | Duplicate Accounts | How are duplicate registrations handled? | **Decision:** Unique database constraints on Phone Number and Email reject duplicate registration attempts with HTTP 409 Conflict. |
| **Q-05** | Top-Up Boundaries | Are there limits for digital wallet top-ups? | **Decision:** Top-ups share the single-transaction minimum of 5.00 EGP and maximum of 10,000.00 EGP to align with payment boundaries. |
| **Q-06** | Simulated Card Top-Up | How is simulated card payment validated? | **Decision:** Handled via a mock card gateway component returning instant success for valid card lengths and amounts. |
| **Q-07** | Agent Cash Top-Up | How is agent cash top-up processed? | **Decision:** Agent terminal initiates top-up; agent wallet must have sufficient funds or terminal authorized credit to credit customer. |
| **Q-08** | Transaction History | Should ledger movements be visible to customers? | **Decision:** Customers view high-level payments, top-ups, and refunds. Raw internal ledger debit/credit pairs are visible only to Support and Audit. |
| **Q-09** | Disabled Billers | Should disabled billers be hidden from customer catalog? | **Decision:** Disabled billers are marked `IsActive = false`; catalog filtering hides them from new inquiries while allowing history lookup. |
| **Q-10** | In-Flight Payments on Biller Disable | What happens to in-flight payments if admin disables biller? | **Decision:** Existing pending payments in `SentToBiller` or `Unknown` proceed to completion or reconciliation; only new inquiries are rejected. |
| **Q-11** | Required Input Fields | What are the exact input parameters for each biller? | **Decision:** Stored in `REQUIRED_INPUT_FIELD` metadata (e.g., ElectroCo requires `MeterNumber`, TopUpNet requires `MobileNumber`). |
| **Q-12** | Bill Inquiry Support | Does bill inquiry apply to all billers? | **Decision:** Live inquiry applies to ElectroCo and AquaCo. TopUpNet requires user-entered amount; NetCo batch relies on pre-billed statements. |
| **Q-13** | Single Limit Scope | Does the 5–10,000 EGP single limit apply to bill amount or total? | **Decision:** Applied to the total charge deducted from the wallet (Bill Amount + Service Fee) to prevent total balance overdrafts. |
| **Q-14** | Daily Limit Scope | Are service fees counted toward daily limits? | **Decision:** Yes. The cumulative daily limit measures total money deducted from the customer's wallet across all transactions in 24 hours. |
| **Q-15** | Daily Limit Reservation | At what point is daily limit quota reserved? | **Decision:** Evaluated and counted during initial validation and hold creation (`FundsHeld`); restored if payment is `Rejected` or `Failed`. |
| **Q-16** | Idempotency Mismatch | What if the same idempotency key is sent with different parameters? | **Decision:** Returns HTTP 422 Unprocessable Entity with error "Idempotency key payload mismatch". |
| **Q-17** | Idempotency Retention | How long are idempotency keys retained? | **Decision:** Keys are stored in the database with a 24-hour expiration window matching daily operational cycles. |
| **Q-18** | Retry Scheduling | How are the 1, 5, and 15-minute retry intervals measured? | **Decision:** Stored as scheduled execution times measured consecutively from the initial timeout event timestamp. |
| **Q-19** | Biller Retry Query | Which billers support the retry/query mechanism? | **Decision:** Supported for ElectroCo and TopUpNet via dedicated status-check endpoints; NetCo relies strictly on daily reconciliation. |
| **Q-20** | Unknown Terminal State | Does a payment remain in `Unknown` indefinitely if retries fail? | **Decision:** Yes. After 3 retries, payment stays in `Unknown` until the nightly settlement file resolves it to `Completed` or `Failed`. |
| **Q-21** | Evidence for Refund | What evidence is required to release an `Unknown` hold? | **Decision:** An affirmative confirmation from the biller that payment was not processed (via webhook, status check, or settlement discrepancy). |
| **Q-22** | Completed Refund Policy | Can a completed payment transition to Refunded? | **Decision:** No. `Completed` is terminal in the payment state machine. Post-completion disputes use the separate `REFUND_REQUEST` flow (see Section 9). |
| **Q-23** | Callback Payload Contract | How does TopUpNet identify the original transaction in callbacks? | **Decision:** The callback payload must contain `PaymentReference` (matching PayLink ID) and `ExternalTransactionId` from TopUpNet. |
| **Q-24** | Out-of-Order Callbacks | How are out-of-order callbacks handled? | **Decision:** The state machine rejects transitions if payment is already in `Completed` or `Failed`, treating late callbacks as duplicate events. |
| **Q-25** | Callback Authentication | How are mock biller callbacks authenticated? | **Decision:** Mock billers supply an API secret token in the `X-Biller-Signature` HTTP header, verified by the callback handler. |

---

# 9. Identified Inconsistencies and Documented Resolutions

### Reconciliation of FR-27 with Payment State Lifecycle (Section 2.5)

**The Conflict:**  
In Section 2.5 of the student brief, the payment state lifecycle strictly defines:
- `Completed`, `Rejected`, and `Refunded` as final, absorbing states.
- The only permitted transition to `Refunded` is from `Failed` (`Failed` $\rightarrow$ `Refunded` when held funds are released).
- There is **no state transition** from `Completed` to `Refunded`.

However, **FR-27** states:  
*"A customer can request a refund of a completed payment; support approves it."*

**Architectural Resolution:**  
To prevent breaking the core payment finite state machine while honoring FR-27, the team has implemented the following design pattern:

1. **Payment Record Immutability:**  
   Once a payment reaches `Completed`, its lifecycle state remains `Completed` permanently. This guarantees that financial statements, biller payment receipts, and audit histories remain 100% faithful to the historical event.
2. **Dedicated Refund Dispute Entity (`REFUND_REQUEST`):**  
   Post-completion refunds are handled as a separate business entity (`REFUND_REQUEST`) in the database (modeled in `docs/design/Erd.mmd`).
3. **Ledger-Based Financial Compensation:**  
   When support approves a completed payment refund:
   - The original `PAYMENT` status is not altered.
   - The `REFUND_REQUEST` status transitions from `PendingApproval` to `Approved`.
   - A new compensating `LEDGER_ENTRY` of type `DisputeRefund` is recorded, crediting the customer's wallet balance.
   - A full audit trail links the compensating ledger entry to the approved refund request and originating payment reference.

---

# 10. Human Review Checklist & Sign-Off

The team has verified this requirements pack against all Phase 1 criteria:

- [x] Problem Summary accurately describes PayLink's domain and technical challenges.
- [x] Internal and external stakeholders identified with explicit interests and operational roles.
- [x] Complete set of **28 User Stories** (FR-1 through FR-28) authored with Gherkin (`Given / When / Then`) criteria.
- [x] All official priorities (`Must`, `Should`, `Could`) strictly preserved from Section 3.2.
- [x] Both positive paths and failure/edge cases specified for every requirement.
- [x] All 6 Non-Functional Requirements defined with measurable targets and testing strategies.
- [x] Consolidated Requirements Priority Matrix established.
- [x] Technology stack (.NET 10, SQL Server 2022, Modular Monolith) officially declared.
- [x] Confirmed business rules documented in full configuration alignment.
- [x] 25 identified ambiguities resolved with documented architectural decisions.
- [x] Payment lifecycle consistency resolved between Section 2.5 and FR-27.
- [x] Entities and terminology match design diagrams (`Erd.mmd`, `paylink-domain-class.puml`, `paylink-sequence-paybill.puml`).

**Sign-off:** Requirements & Product Lead (Member 1 & Member 4)  
**Date:** 2026-11-25  
**Version:** 1.0.0 (Phase 1 Final)
