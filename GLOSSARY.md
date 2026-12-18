# PayLink

PayLink is an Egyptian utility bill-payment and digital wallet backend where customers and agents pay bills across heterogeneous billers and receive payment outcome notifications.

## Language

**Biller**:
A utility company or service provider (such as ElectroCo, AquaCo, or TopUpNet) that issues bills and receives payments.
_Avoid_: Provider, Vendor, Merchant

**Biller Service**:
A distinct payable product offered by a Biller, with its own active status, amount bounds, and required customer inputs.
_Avoid_: Utility, Product

**Customer Input**:
The biller-specific account identifier or parameters (such as a meter number or mobile phone number) required to inquire about or pay a bill.
_Avoid_: MeterNumber (as a universal name), ExtraFields, Payload

**Bill Inquiry**:
A pre-payment lookup against a live biller that retrieves the current bill amount due alongside the applicable service fee and total amount.
_Avoid_: Quote, BillCheck

**Biller Outcome**:
The normalized result of submitting a payment to a biller: `Success` (confirmed paid), `Accepted` (acknowledged for asynchronous callback resolution), `Refused` (explicitly rejected by the biller), or `Timeout` (no timely response, leaving settlement uncertain).
_Avoid_: Paid, BillerStatus

**Biller Callback**:
An asynchronous webhook notification sent by an external biller reporting the final outcome of an accepted payment, deduplicated per external event.
_Avoid_: WebhookReturn, Pushback

**Service Fee**:
The fee charged by PayLink on top of the bill amount, calculated from biller category rules or active promotional periods.
_Avoid_: Charge, Commission (which is what an agent earns)

**Notification**:
A customer-facing payment confirmation or failure alert dispatched over SMS, Email, or Push channels.
_Avoid_: Alert, ReceiptMessage

**Notification Status**:
The delivery lifecycle state of a Notification: `Pending`, `PendingRetry` (awaiting retry after transient failure), `Sent`, or `Undelivered` (exhausted retry attempts).
_Avoid_: Failed (as a terminal status name)

**Idempotency Key**:
A client-generated unique token sent in the `Idempotency-Key` header per payment attempt and reused across retries of that same attempt to prevent duplicate charges.
_Avoid_: RequestId, TransactionToken (as a retry-safe key)

**Required Input Field**:
A metadata descriptor on a Biller Service defining the key, label, validation, and type of a Customer Input field rendered dynamically by the frontend.
_Avoid_: DynamicProp, ExtraFieldSchema

**Role Workspace**:
The role-scoped UI section (Customer, Agent, or Admin/Support) exposed by the frontend based on the authenticated account's role.
_Avoid_: PortalApp, SeparateSite
