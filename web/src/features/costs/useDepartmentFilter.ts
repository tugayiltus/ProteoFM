import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import type { Entry } from '../assets/assets';
import { fullName, useAllDepartments } from '../departments/departments';
import { useUnreadLabel } from '../insights/useUnreadLabel';

/** The department that stands in the address of a list. After a reload only its id is known, so its name is read again. */
export function useDepartmentFilter(address: ReturnType<typeof useAddressFilter>, canSee: boolean) {
  const { t } = useTranslation();
  const unread = useUnreadLabel();
  const [chosen, setChosen] = useState<Entry | null>(null);
  const id = address.id('department');
  const isKnown = chosen?.id === id;
  const { data, error } = useAllDepartments(canSee && id !== null && !isKnown);
  const read = (): Entry | null => {
    const found = data?.find((department) => department.id === id);
    return id === null ? null : { id, label: found ? fullName(found.path, found.name) : data ? t('insights.hiddenChoice') : unread(error) };
  };
  return {
    value: isKnown ? chosen : read(),
    onChange: (next: Entry | null) => {
      setChosen(next);
      address.change('department', next?.id ?? null);
    },
  };
}
