import { useState, type FormEvent } from 'react';
import type {
  BillerIntegrationMode,
  BillerServiceDetails,
  RequiredInputField,
  ServiceFeeCategory,
} from '../api/billers';

const FEE_CATEGORIES: ServiceFeeCategory[] = [
  'Electricity',
  'Water',
  'MobileTopUp',
  'Internet',
];

const INTEGRATION_MODES: BillerIntegrationMode[] = ['LiveSync', 'LiveAsync', 'Batch'];

const FIELD_DATA_TYPES = ['string', 'number', 'integer', 'phone', 'email', 'date'] as const;

export interface ServiceEditorSubmitValues {
  code: string;
  name: string;
  feeCategory: ServiceFeeCategory;
  integrationMode: BillerIntegrationMode;
  minAmount: number;
  maxAmount: number;
  isActive: boolean;
  requiredInputFields: RequiredInputField[];
}

interface AdminServiceEditorFormProps {
  mode: 'add' | 'edit';
  initialService?: BillerServiceDetails;
  isPending: boolean;
  serverError: string | null;
  onSubmit: (values: ServiceEditorSubmitValues) => void;
  onCancel: () => void;
}

/**
 * Form for adding or editing a Biller Service, including amount bounds,
 * FeeCategory, IntegrationMode, and the Required Input Field schema builder.
 */
export function AdminServiceEditorForm({
  mode,
  initialService,
  isPending,
  serverError,
  onSubmit,
  onCancel,
}: AdminServiceEditorFormProps) {
  const [code, setCode] = useState(initialService?.code ?? '');
  const [name, setName] = useState(initialService?.name ?? '');
  const [feeCategory, setFeeCategory] = useState<ServiceFeeCategory>(
    initialService?.feeCategory ?? 'Electricity',
  );
  const [integrationMode, setIntegrationMode] = useState<BillerIntegrationMode>(
    initialService?.integrationMode ?? 'LiveSync',
  );
  const [minAmount, setMinAmount] = useState(
    initialService ? String(initialService.minAmount) : '10',
  );
  const [maxAmount, setMaxAmount] = useState(
    initialService ? String(initialService.maxAmount) : '5000',
  );
  const [isActive, setIsActive] = useState(initialService?.isActive ?? true);
  const [fields, setFields] = useState<RequiredInputField[]>(
    initialService?.requiredInputFields.map((f) => ({ ...f })) ?? [],
  );
  const [validationError, setValidationError] = useState<string | null>(null);

  const addField = () => {
    setFields((prev) => [
      ...prev,
      { fieldName: '', displayName: '', dataType: 'string', isRequired: true },
    ]);
  };

  const updateField = (index: number, patch: Partial<RequiredInputField>) => {
    setFields((prev) => prev.map((item, i) => (i === index ? { ...item, ...patch } : item)));
  };

  const removeField = (index: number) => {
    setFields((prev) => prev.filter((_, i) => i !== index));
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const trimmedCode = code.trim();
    const trimmedName = name.trim();
    const trimmedMin = minAmount.trim();
    const trimmedMax = maxAmount.trim();
    const min = Number(trimmedMin);
    const max = Number(trimmedMax);

    if (mode === 'add' && !trimmedCode) {
      setValidationError('Biller Service code is required.');
      return;
    }
    if (!trimmedName) {
      setValidationError('Biller Service name is required.');
      return;
    }
    if (
      !trimmedMin ||
      !trimmedMax ||
      !Number.isFinite(min) ||
      min < 0 ||
      !Number.isFinite(max) ||
      max < min
    ) {
      setValidationError('Min and max amounts are required, and max must be at least min.');
      return;
    }

    const seenKeys = new Set<string>();
    const normalizedFields: RequiredInputField[] = [];
    for (const field of fields) {
      const fieldName = field.fieldName.trim();
      const displayName = field.displayName.trim();
      if (!fieldName || !displayName) {
        setValidationError('Each Required Input Field must have a field key and display label.');
        return;
      }
      const lowerKey = fieldName.toLowerCase();
      if (seenKeys.has(lowerKey)) {
        setValidationError(`Duplicate input field key '${fieldName}'.`);
        return;
      }
      seenKeys.add(lowerKey);
      normalizedFields.push({
        fieldName,
        displayName,
        dataType: field.dataType.trim() || 'string',
        isRequired: field.isRequired,
      });
    }

    setValidationError(null);
    onSubmit({
      code: trimmedCode,
      name: trimmedName,
      feeCategory,
      integrationMode,
      minAmount: min,
      maxAmount: max,
      isActive,
      requiredInputFields: normalizedFields,
    });
  };

  const errorMessage = validationError ?? serverError;

  return (
    <form
      data-testid="service-editor-form"
      onSubmit={handleSubmit}
      className="mt-3 space-y-4 rounded-lg border border-indigo-200 bg-indigo-50/40 p-4"
    >
      <h4 className="text-sm font-semibold text-slate-900">
        {mode === 'add'
          ? 'Add Biller Service'
          : `Edit Biller Service (${initialService?.code})`}
      </h4>

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {mode === 'add' && (
          <div>
            <label htmlFor="svc-code" className="block text-xs font-medium text-slate-700">
              Biller Service Code
            </label>
            <input
              id="svc-code"
              type="text"
              value={code}
              onChange={(e) => setCode(e.target.value)}
              placeholder="e.g. ELEC_PREPAID"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
            />
          </div>
        )}

        <div>
          <label htmlFor="svc-name" className="block text-xs font-medium text-slate-700">
            Biller Service Name
          </label>
          <input
            id="svc-name"
            type="text"
            value={name}
            onChange={(e) => setName(e.target.value)}
            placeholder="e.g. Prepaid Card"
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
          />
        </div>

        <div>
          <label htmlFor="svc-fee-category" className="block text-xs font-medium text-slate-700">
            Fee Category
          </label>
          <select
            id="svc-fee-category"
            value={feeCategory}
            onChange={(e) => setFeeCategory(e.target.value as ServiceFeeCategory)}
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
          >
            {FEE_CATEGORIES.map((cat) => (
              <option key={cat} value={cat}>
                {cat}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label htmlFor="svc-integration-mode" className="block text-xs font-medium text-slate-700">
            Integration Mode
          </label>
          <select
            id="svc-integration-mode"
            value={integrationMode}
            onChange={(e) => setIntegrationMode(e.target.value as BillerIntegrationMode)}
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
          >
            {INTEGRATION_MODES.map((m) => (
              <option key={m} value={m}>
                {m}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label htmlFor="svc-min-amount" className="block text-xs font-medium text-slate-700">
            Min Amount (EGP)
          </label>
          <input
            id="svc-min-amount"
            type="number"
            min="0"
            step="0.01"
            value={minAmount}
            onChange={(e) => setMinAmount(e.target.value)}
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
          />
        </div>

        <div>
          <label htmlFor="svc-max-amount" className="block text-xs font-medium text-slate-700">
            Max Amount (EGP)
          </label>
          <input
            id="svc-max-amount"
            type="number"
            min="0"
            step="0.01"
            value={maxAmount}
            onChange={(e) => setMaxAmount(e.target.value)}
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-sm text-slate-900"
          />
        </div>

        {mode === 'add' && (
          <div className="flex items-end pb-1">
            <label className="inline-flex items-center gap-2 text-xs font-medium text-slate-700">
              <input
                type="checkbox"
                checked={isActive}
                onChange={(e) => setIsActive(e.target.checked)}
                className="h-4 w-4 rounded border-slate-300 text-indigo-600"
              />
              Active
            </label>
          </div>
        )}
      </div>

      {/* Required Input Field schema builder */}
      <div className="space-y-2 rounded-md border border-slate-200 bg-white p-3">
        <div className="flex items-center justify-between gap-2">
          <span className="text-xs font-semibold text-slate-800">
            Required Input Fields (Customer Input schema)
          </span>
          <button
            type="button"
            onClick={addField}
            className="rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50"
          >
            Add Input Field
          </button>
        </div>

        {fields.length === 0 ? (
          <p className="text-xs text-slate-500">No input fields configured.</p>
        ) : (
          <div className="space-y-2">
            {fields.map((field, index) => (
              <div
                key={index}
                className="grid items-end gap-2 rounded border border-slate-100 bg-slate-50 p-2 sm:grid-cols-5"
              >
                <div>
                  <label
                    htmlFor={`field-key-${index}`}
                    className="block text-[11px] font-medium text-slate-600"
                  >
                    Field Key
                  </label>
                  <input
                    id={`field-key-${index}`}
                    aria-label={`Field Key ${index + 1}`}
                    type="text"
                    value={field.fieldName}
                    onChange={(e) => updateField(index, { fieldName: e.target.value })}
                    placeholder="e.g. MeterNumber"
                    className="mt-0.5 w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900"
                  />
                </div>
                <div>
                  <label
                    htmlFor={`field-label-${index}`}
                    className="block text-[11px] font-medium text-slate-600"
                  >
                    Display Label
                  </label>
                  <input
                    id={`field-label-${index}`}
                    aria-label={`Display Label ${index + 1}`}
                    type="text"
                    value={field.displayName}
                    onChange={(e) => updateField(index, { displayName: e.target.value })}
                    placeholder="e.g. Meter Number"
                    className="mt-0.5 w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900"
                  />
                </div>
                <div>
                  <label
                    htmlFor={`field-type-${index}`}
                    className="block text-[11px] font-medium text-slate-600"
                  >
                    Data Type
                  </label>
                  <select
                    id={`field-type-${index}`}
                    aria-label={`Data Type ${index + 1}`}
                    value={field.dataType}
                    onChange={(e) => updateField(index, { dataType: e.target.value })}
                    className="mt-0.5 w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900"
                  >
                    {field.dataType &&
                      !FIELD_DATA_TYPES.includes(
                        field.dataType as (typeof FIELD_DATA_TYPES)[number],
                      ) && (
                        <option value={field.dataType}>{field.dataType}</option>
                      )}
                    {FIELD_DATA_TYPES.map((dt) => (
                      <option key={dt} value={dt}>
                        {dt}
                      </option>
                    ))}
                  </select>
                </div>
                <label className="inline-flex items-center gap-1.5 pb-1 text-xs text-slate-700">
                  <input
                    type="checkbox"
                    checked={field.isRequired}
                    onChange={(e) => updateField(index, { isRequired: e.target.checked })}
                    className="h-3.5 w-3.5 rounded border-slate-300 text-indigo-600"
                  />
                  Required
                </label>
                <div className="flex justify-end">
                  <button
                    type="button"
                    onClick={() => removeField(index)}
                    className="rounded border border-rose-200 bg-white px-2 py-1 text-xs font-medium text-rose-700 hover:bg-rose-50"
                  >
                    Remove
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>

      {errorMessage && (
        <p role="alert" className="text-xs font-medium text-rose-600">
          {errorMessage}
        </p>
      )}

      <div className="flex items-center gap-2">
        <button
          type="submit"
          disabled={isPending}
          className="rounded-md bg-indigo-600 px-3.5 py-1.5 text-xs font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
        >
          {isPending ? 'Saving...' : 'Save Biller Service'}
        </button>
        <button
          type="button"
          onClick={onCancel}
          className="rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
        >
          Cancel
        </button>
      </div>
    </form>
  );
}
