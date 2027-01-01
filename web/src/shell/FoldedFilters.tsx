import { Collapsible } from '@astryxdesign/core/Collapsible';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';

/** The filters that a person needs less often. They are drawn, and read their lists, when somebody opens them. The button counts those that are set. */
export function FoldedFilters({ number, children }: { number: number; children: ReactNode }) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  return (
    <Collapsible
      trigger={number > 0 ? t('workOrders.moreFiltersSet', { number }) : t('workOrders.moreFilters')}
      isOpen={isOpen}
      onOpenChange={setIsOpen}
    >
      {isOpen && children}
    </Collapsible>
  );
}
