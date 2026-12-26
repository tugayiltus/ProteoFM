import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId } from '../assets/assets';
import { procedureEntry, type ProcedureEntry } from './procedures';

interface Props {
  value: ProcedureEntry | null;
  onChange: (entry: ProcedureEntry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
  isRequired?: boolean;
}

/** Finds a procedure that new work can get: published and in use. */
export function ProcedurePicker(props: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useCallback(async (search: string): Promise<ProcedureEntry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, published: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/procedures', { params: { path: { orgId }, query } }));
    return items.flatMap((item) => (item.publishedNumber === null ? [] : [procedureEntry(item, item.publishedNumber)]));
  }, [orgId]);
  return (
    <RecordPicker
      {...props}
      label={t('workProcedure.title')}
      placeholder={t('workProcedure.find')}
      none={t('workProcedure.noMatch')}
      find={find}
    />
  );
}
