# PayLink – Software Requirements Specification
**Document:** Requirements Specification – Member 1 Contribution  
**Project:** PayLink – Bill Payment and Digital Wallet Backend  
**Role:** Member 1 – Requirements Lead  
**Scope:** Problem Summary, Stakeholders, FR-1 to FR-14, Questions and Ambiguities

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

This document covers the Member 1 contribution only: the problem summary, stakeholders, functional requirements FR-1 through FR-14, and identified questions and ambiguities.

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

# 4. Questions and Ambiguities

The following points require discussion with the team or instructor before they become final implementation decisions.

The official project brief does not define all the necessary details. Therefore, these points are recorded as questions rather than assumed requirements.

## 4.1 Customer Registration and Verification

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-01 | Which customer information is required during registration? | Agree on the required fields before implementation. |
| Q-02 | How is customer identity verified when registering? | Confirm whether registration automatically assigns Basic verification or requires an initial verification step. |
| Q-03 | What is the process for upgrading a Basic account to Verified? | Define the verification procedure and who approves the upgrade. |
| Q-04 | How does the system handle duplicate registration attempts? | Define the unique customer identifier and duplicate-account behavior. |

## 4.2 Wallet Management

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-05 | Are there minimum and maximum limits for wallet top-ups? | Ask the instructor whether separate top-up limits exist. |
| Q-06 | Does a simulated card top-up require a separate confirmation step? | Define what constitutes a successful simulated card top-up. |
| Q-07 | How is agent cash top-up confirmed? | Define when an agent's cash transaction is considered successful. |
| Q-08 | Should transaction history display all financial movements or only customer-facing transactions? | Agree on the transaction history scope and displayed information. |

## 4.3 Biller Catalog and Bill Inquiry

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-09 | Should disabled billers and services be completely hidden from customers or displayed as unavailable? | Agree on the expected customer-facing behavior. |
| Q-10 | What happens to existing or pending payments when an administrator disables a biller? | Preserve the distinction between new payment availability and existing payment processing, subject to instructor confirmation. |
| Q-11 | What are the exact required input fields for each biller? | Use the fields provided by the official biller contracts. |
| Q-12 | Does FR-8 apply to every biller? | Clarify how bill inquiry works for TopUpNet and NetCo, because TopUpNet uses asynchronous responses while NetCo has no live inquiry. |

## 4.4 Payment Processing

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-13 | Does the single-payment limit of 5–10,000 EGP apply to the bill amount or the final total including service fees? | Confirm the interpretation with the instructor. |
| Q-14 | Are service fees included when calculating the daily payment limit? | Define whether the daily limit counts the bill amount or total amount deducted from the wallet. |
| Q-15 | At what point is a payment counted against the daily limit: initiation, funds hold, or completion? | Define the accounting point consistently. |
| Q-16 | What happens when the same idempotency key is reused with a different payment payload? | Define how mismatched requests are handled. |
| Q-17 | How long should an idempotency key remain valid? | Confirm the required retention period. |
| Q-18 | Are the retry intervals of 1, 5, and 15 minutes measured from the initial timeout or from the preceding retry? | Confirm the exact retry scheduling interpretation. |
| Q-19 | Which billers support the retry/query mechanism, particularly TopUpNet? | Confirm how retries interact with asynchronous callbacks and biller capabilities. |

## 4.5 Payment Lifecycle and Refunds

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-20 | Is a payment in Unknown allowed to remain there indefinitely after the retry attempts are exhausted? | Clarify the reconciliation and final-resolution process. |
| Q-21 | What evidence is sufficient to establish that an Unknown payment was not received by the biller? | Define the confirmation required before releasing funds. |
| Q-22 | Can a Completed payment ever be refunded? | Clarify the conflict between FR-27 and the payment lifecycle. |

## 4.6 Callback Handling

| ID | Question / Ambiguity | Proposed Decision |
|---|---|---|
| Q-23 | What information must TopUpNet include in a callback to identify the original payment? | Confirm the callback contract and payment reference format. |
| Q-24 | How should the system handle callbacks that arrive out of order or after a payment has already reached a final state? | Define the expected callback validation and state-transition behavior. |
| Q-25 | How is callback authenticity verified? | Confirm whether the mock biller contract specifies authentication or signature validation. |

---

# 5. Confirmed Business Rules Relevant to FR-1–FR-14

The following values are taken directly from Section 2.6 of the official assignment.

| Business Rule | Required Value |
|---|---|
| Basic customer daily payment limit | 5,000 EGP |
| Verified customer daily payment limit | 30,000 EGP |
| Minimum single payment | 5 EGP |
| Maximum single payment | 10,000 EGP |
| Electricity service fee | 2.50 EGP fixed |
| Water service fee | 2.50 EGP fixed |
| Mobile top-up service fee | 1.5% of the amount, minimum 1 EGP |
| Internet service fee | 2 EGP up to 200 EGP; 4 EGP above 200 EGP |
| Promotion | Zero fee for one selected biller during a configured promotion period |
| Biller timeout | 10 seconds for live billers |
| Retry schedule | Up to 3 retries after 1, 5, and 15 minutes |
| Financial precision | Exact decimal types; never floating point |

**Important:** The fee calculation rules are shared with FR-16, which is assigned to Member 4. They are included here only where needed to explain the bill inquiry and payment requirements.

---

# 6. Identified Inconsistency in the Official Brief

## Refund of Completed Payments

There is an inconsistency between FR-27 and the payment lifecycle.

The payment lifecycle states that:

- Completed is a final payment state.
- Rejected is a final payment state.
- Refunded is a final payment state.
- The defined transition to Refunded is from Failed when the held funds are released.

However, FR-27 states:

"A customer can request a refund of a completed payment; support approves it."

These statements describe different refund scenarios.

**Proposed action:**

Raise this issue with the instructor and clarify whether:

1. FR-27 should support a separate refund process for previously completed payments, or
2. Refunds are limited to failed payments, following the lifecycle defined in Section 2.5.

**No additional state transition should be introduced until this issue is clarified.**

---

# 7. Human Review Checklist

Before approving this requirements contribution, the team should verify the following:

- [ ] Problem Summary accurately describes the PayLink project.
- [ ] All relevant internal and external stakeholders are identified.
- [ ] Exactly 14 User Stories are included.
- [ ] All IDs from FR-1 through FR-14 are present.
- [ ] Original requirement priorities are preserved.
- [ ] Every User Story contains a clear user, goal, and benefit.
- [ ] Every User Story has Given/When/Then acceptance criteria.
- [ ] Positive and negative scenarios are covered.
- [ ] Wallet balances are derived from ledger entries.
- [ ] Basic and Verified daily limits are correct.
- [ ] Single-payment limits are correct.
- [ ] Payment lifecycle transitions match Section 2.5.
- [ ] Unknown payments are not automatically refunded.
- [ ] Timeout and retry rules match the official brief.
- [ ] Duplicate requests and callbacks are handled correctly.
- [ ] All identified ambiguities are discussed with the team or instructor.
- [ ] The FR-27 refund inconsistency is raised for clarification.
- [ ] Member 4's FR-15 through FR-28 are integrated into the final requirements document.
- [ ] The final requirements document is reviewed and approved by the team.

---

# 8. Document Scope and Ownership

This document represents the Member 1 contribution to the PayLink Requirements Specification.

**Member 1 responsibilities:**
- Problem Summary.
- Stakeholder Identification.
- FR-1 through FR-14 User Stories.
- Acceptance Criteria.
- Identification of Questions and Ambiguities.
- Review and integration of the complete requirements document.

**Member 4 responsibilities:**
- FR-15 through FR-28 User Stories.
- Non-Functional Requirements.
- Requirements Priorities.
- Review and integration with Member 1.

The final team document must contain the complete set of at least 25 User Stories, at least 6 measurable Non-Functional Requirements, priorities, and documented decisions.

**End of Member 1 Requirements Contribution.**