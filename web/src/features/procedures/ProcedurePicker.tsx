import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { procedureEntry, type ProcedureEntry } from './procedures';

/** `T` is what the page knows about the procedure that it starts with. A plan, for example, names no version. */
interface Props<T extends Entry> {
  value: T | null;
  onChange: (entry: T | ProcedureEntry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
  isRequired?: boolean;
  /** For another use than the instructions of a piece of work. */
  label?: string;
}

/** Finds a procedure that new work can get: published and in use. */
export function ProcedurePicker<T extends Entry = ProcedureEntry>(props: Props<T>) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useCallback(async (search: string): Promise<ProcedureEntry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, published: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/procedures', { params: { path: { orgId }, query } }));
    return items.flatMap((item) => (item.publishedNumber === null ? [] : [procedureEntry(item, item.publishedNumber)]));
  }, [orgId]);
  return (
    <RecordPicker<T | ProcedureEntry>
      {...props}
      label={props.label ?? t('workProcedure.title')}
      placeholder={t('workProcedure.find')}
      none={t('workProcedure.noMatch')}
      find={find}
    />
  );
}
