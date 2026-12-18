import { useId, useRef, type KeyboardEvent, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';

export interface WorkspaceTabItem {
  id: string;
  label: string;
  content: ReactNode;
}

interface WorkspaceTabsProps {
  ariaLabel: string;
  tabs: WorkspaceTabItem[];
}

/**
 * Accessible tabbed navigation for Role Workspaces, synced with the `?tab=` URL
 * query parameter and supporting ArrowLeft/ArrowRight/Home/End keyboard navigation.
 */
export function WorkspaceTabs({ ariaLabel, tabs }: WorkspaceTabsProps) {
  const baseId = useId();
  const [searchParams, setSearchParams] = useSearchParams();
  const tabRefs = useRef<Array<HTMLButtonElement | null>>([]);

  const requestedTab = searchParams.get('tab');
  const activeIndex = Math.max(
    0,
    tabs.findIndex((tab) => tab.id === requestedTab),
  );
  const activeTab = tabs[activeIndex];

  function selectTab(index: number, focus = false) {
    const target = tabs[index];
    if (!target) return;
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        next.set('tab', target.id);
        return next;
      },
      { replace: true },
    );
    if (focus) {
      tabRefs.current[index]?.focus();
    }
  }

  function handleKeyDown(event: KeyboardEvent<HTMLButtonElement>, index: number) {
    if (event.key === 'ArrowRight') {
      event.preventDefault();
      selectTab((index + 1) % tabs.length, true);
    } else if (event.key === 'ArrowLeft') {
      event.preventDefault();
      selectTab((index - 1 + tabs.length) % tabs.length, true);
    } else if (event.key === 'Home') {
      event.preventDefault();
      selectTab(0, true);
    } else if (event.key === 'End') {
      event.preventDefault();
      selectTab(tabs.length - 1, true);
    }
  }

  if (!activeTab) {
    return null;
  }

  return (
    <div className="space-y-4">
      <div
        role="tablist"
        aria-label={ariaLabel}
        className="flex flex-wrap gap-1.5 rounded-xl border border-slate-200 bg-white p-1.5 shadow-sm"
      >
        {tabs.map((tab, index) => {
          const isSelected = index === activeIndex;
          const tabId = `${baseId}-tab-${tab.id}`;
          const panelId = `${baseId}-panel-${tab.id}`;

          return (
            <button
              key={tab.id}
              ref={(el) => {
                tabRefs.current[index] = el;
              }}
              id={tabId}
              type="button"
              role="tab"
              aria-selected={isSelected}
              aria-controls={panelId}
              tabIndex={isSelected ? 0 : -1}
              onClick={() => selectTab(index)}
              onKeyDown={(e) => handleKeyDown(e, index)}
              className={`rounded-lg px-3.5 py-2 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1 ${
                isSelected
                  ? 'bg-indigo-600 text-white shadow-sm'
                  : 'text-slate-700 hover:bg-slate-100 hover:text-slate-900'
              }`}
            >
              {tab.label}
            </button>
          );
        })}
      </div>

      <div
        id={`${baseId}-panel-${activeTab.id}`}
        role="tabpanel"
        aria-labelledby={`${baseId}-tab-${activeTab.id}`}
      >
        {activeTab.content}
      </div>
    </div>
  );
}
