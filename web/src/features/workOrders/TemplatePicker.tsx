import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import type { WorkOrderTemplateItem } from './templates';

/** A found template. One that was only read by name has no values. */
export type TemplateEntry = Entry & { template?: WorkOrderTemplateItem };

interface Props {
  label?: string;
  value: TemplateEntry | null;
  onChange: (entry: TemplateEntry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
  isRequired?: boolean;
  /** The template that must not be offered. */
  ownId?: string | undefined;
}

/** Finds an active template on the server while the person types. */
export function TemplatePicker({ label, ownId, ...props }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useCallback(async (search: string): Promise<TemplateEntry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-order-templates', { params: { path: { orgId }, query } }));
    return items.filter(({ id }) => id !== ownId).map((template) => ({ id: template.id, label: template.name, template }));
  }, [orgId, ownId]);
  return (
    <RecordPicker {...props} label={label ?? t('templates.template')} placeholder={t('templates.find')} none={t('templates.none')} find={find} />
  );
}
