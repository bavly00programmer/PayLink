import { useState } from 'react';
import type { AccountSummary } from '../api/auth';
import { AdminBillerCatalogSection } from '../components/AdminBillerCatalogSection';
import { AdminCustomerAndAgentSection } from '../components/AdminCustomerAndAgentSection';
import { AdminFinancialAnalyticsSection } from '../components/AdminFinancialAnalyticsSection';
import { AdminPromotionsAndFeeQuoteSection } from '../components/AdminPromotionsAndFeeQuoteSection';
import { AdminSettlementReconciliationSection } from '../components/AdminSettlementReconciliationSection';
import { AgentCustomerLookupSection } from '../components/AgentCustomerLookupSection';
import { AgentPaymentHistorySection } from '../components/AgentPaymentHistorySection';
import { BillerCatalogInquirySection } from '../components/BillerCatalogInquirySection';
import { CustomerPaymentHistorySection } from '../components/CustomerPaymentHistorySection';
import { CustomerWalletSection } from '../components/CustomerWalletSection';
import { SupportCustomerAccountSection } from '../components/SupportCustomerAccountSection';
import { SupportRefundReviewSection } from '../components/SupportRefundReviewSection';

/** Customer Role Workspace landing view with wallet overview, ledger, top-up, biller inquiry, and payment history. */
export function CustomerWorkspacePage() {
  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-slate-900">Customer Workspace</h1>
        <p className="mt-1 text-sm text-slate-600">
          Manage your digital wallet, inquire about bills, pay utilities, and track receipts.
        </p>
      </section>

      <CustomerWalletSection />
      <BillerCatalogInquirySection />
      <CustomerPaymentHistorySection />
    </div>
  );
}

/** Agent Role Workspace landing view with customer lookup, cash top-up, and pay-on-behalf. */
export function AgentWorkspacePage() {
  const [selectedCustomer, setSelectedCustomer] = useState<AccountSummary | null>(null);

  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-slate-900">Agent Workspace</h1>
        <p className="mt-1 text-sm text-slate-600">
          Perform customer cash top-ups and pay bills on behalf of walk-in customers.
        </p>
      </section>

      <AgentCustomerLookupSection
        selectedCustomer={selectedCustomer}
        onSelectCustomer={setSelectedCustomer}
      />

      <BillerCatalogInquirySection selectedCustomerId={selectedCustomer?.userId ?? null} />

      <AgentPaymentHistorySection />
    </div>
  );
}

/** Admin Role Workspace landing view with Biller & Biller Service Catalog management. */
export function AdminWorkspacePage() {
  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-slate-900">Admin Workspace</h1>
        <p className="mt-1 text-sm text-slate-600">
          Configure Billers, Biller Services, Service Fee rules, accounts, reconciliation, and analytics.
        </p>
      </section>

      <AdminBillerCatalogSection />
      <AdminPromotionsAndFeeQuoteSection />
      <AdminCustomerAndAgentSection />
      <AdminSettlementReconciliationSection />
      <AdminFinancialAnalyticsSection />
    </div>
  );
}

/** SupportEmployee Role Workspace landing view with refund review and customer account blocks. */
export function SupportWorkspacePage() {
  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-slate-900">Support Workspace</h1>
        <p className="mt-1 text-sm text-slate-600">
          Review refund requests and manage customer account blocks.
        </p>
      </section>

      <SupportRefundReviewSection />
      <SupportCustomerAccountSection />
    </div>
  );
}
