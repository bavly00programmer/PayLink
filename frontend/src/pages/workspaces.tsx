import { useCallback, useState } from 'react';
import { lookupCustomerForAgent, type AgentCustomerLookupResult } from '../api/agents';
import { AdminAuditLogSection } from '../components/AdminAuditLogSection';
import { AdminBillerCatalogSection } from '../components/AdminBillerCatalogSection';
import { AdminCustomerAndAgentSection } from '../components/AdminCustomerAndAgentSection';
import { AdminFinancialAnalyticsSection } from '../components/AdminFinancialAnalyticsSection';
import { AdminPromotionsAndFeeQuoteSection } from '../components/AdminPromotionsAndFeeQuoteSection';
import { AdminSettlementReconciliationSection } from '../components/AdminSettlementReconciliationSection';
import { AgentCustomerLookupSection } from '../components/AgentCustomerLookupSection';
import { AgentPaymentHistorySection } from '../components/AgentPaymentHistorySection';
import { AgentWalletSection } from '../components/AgentWalletSection';
import { BillerCatalogInquirySection } from '../components/BillerCatalogInquirySection';
import { CustomerPaymentHistorySection } from '../components/CustomerPaymentHistorySection';
import { CustomerWalletSection } from '../components/CustomerWalletSection';
import { SupportCustomerAccountSection } from '../components/SupportCustomerAccountSection';
import { SupportPaymentSearchSection } from '../components/SupportPaymentSearchSection';
import { SupportRefundReviewSection } from '../components/SupportRefundReviewSection';
import { WorkspaceTabs } from '../components/ui/Tabs';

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

      <WorkspaceTabs
        ariaLabel="Customer workspace sections"
        tabs={[
          { id: 'wallet', label: 'Wallet', content: <CustomerWalletSection /> },
          { id: 'pay-bills', label: 'Pay Bills', content: <BillerCatalogInquirySection /> },
          {
            id: 'history',
            label: 'Payment History',
            content: <CustomerPaymentHistorySection />,
          },
        ]}
      />
    </div>
  );
}

/** Agent Role Workspace landing view with customer lookup, cash top-up, pay-on-behalf, wallet, and history. */
export function AgentWorkspacePage() {
  const [selectedCustomer, setSelectedCustomer] = useState<AgentCustomerLookupResult | null>(null);

  const refreshSelectedCustomer = useCallback(async () => {
    if (!selectedCustomer) return;
    try {
      const updated = await lookupCustomerForAgent(selectedCustomer.userId);
      setSelectedCustomer(updated);
    } catch {
      // Keep existing selection if refresh fails
    }
  }, [selectedCustomer]);

  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-slate-900">Agent Workspace</h1>
        <p className="mt-1 text-sm text-slate-600">
          Perform customer cash top-ups and pay bills on behalf of walk-in customers.
        </p>
      </section>

      <WorkspaceTabs
        ariaLabel="Agent workspace sections"
        tabs={[
          {
            id: 'customers',
            label: 'Customer & Cash Top-Up',
            content: (
              <AgentCustomerLookupSection
                selectedCustomer={selectedCustomer}
                onSelectCustomer={setSelectedCustomer}
              />
            ),
          },
          {
            id: 'pay-on-behalf',
            label: 'Pay on Behalf',
            content: (
              <BillerCatalogInquirySection
                selectedCustomer={selectedCustomer}
                onCustomerBalanceRefresh={() => {
                  void refreshSelectedCustomer();
                }}
              />
            ),
          },
          {
            id: 'wallet',
            label: 'Agent Wallet & Ledger',
            content: <AgentWalletSection />,
          },
          {
            id: 'history',
            label: 'Commission & History',
            content: <AgentPaymentHistorySection />,
          },
        ]}
      />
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

      <WorkspaceTabs
        ariaLabel="Admin workspace sections"
        tabs={[
          { id: 'catalog', label: 'Biller Catalog', content: <AdminBillerCatalogSection /> },
          {
            id: 'promotions',
            label: 'Promotions & Fee Quote',
            content: <AdminPromotionsAndFeeQuoteSection />,
          },
          {
            id: 'customers',
            label: 'Customers & Agents',
            content: <AdminCustomerAndAgentSection />,
          },
          {
            id: 'reconciliation',
            label: 'Reconciliation',
            content: <AdminSettlementReconciliationSection />,
          },
          {
            id: 'analytics',
            label: 'Analytics',
            content: <AdminFinancialAnalyticsSection />,
          },
          {
            id: 'audit',
            label: 'Audit Log',
            content: <AdminAuditLogSection />,
          },
        ]}
      />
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

      <WorkspaceTabs
        ariaLabel="Support workspace sections"
        tabs={[
          { id: 'refunds', label: 'Refund Queue', content: <SupportRefundReviewSection /> },
          {
            id: 'customers',
            label: 'Customer Accounts',
            content: <SupportCustomerAccountSection />,
          },
          {
            id: 'search-payment',
            label: 'Search Payment',
            content: <SupportPaymentSearchSection />,
          },
        ]}
      />
    </div>
  );
}
