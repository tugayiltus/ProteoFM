import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { procedureEntry, type ProcedureEntry } from '../procedures/procedures';

interface Props<T extends Entry> {
  value: T | null;
  onChange: (entry: T | ProcedureEntry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** Finds the form of an inspection. A technician who may not open the library sees the forms that are in use here too. */
export function InspectionProcedurePicker<T extends Entry = ProcedureEntry>(props: Props<T>) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useCallback(async (search: string): Promise<ProcedureEntry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/procedures', { params: { path: { orgId }, query } }));
    return items.map((item) => procedureEntry(item, item.number));
  }, [orgId]);
  return (
    <RecordPicker<T | ProcedureEntry>
      {...props}
      label={t('workProcedure.title')}
      placeholder={t('workProcedure.find')}
      none={t('workProcedure.noMatch')}
      find={find}
      isRequired
    />
  );
}
