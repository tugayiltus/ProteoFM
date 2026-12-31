import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { useOrdersOf } from './purchasing';

/** One of the orders of the site that the person sees. The server has no search for them, so all of them are read. */
export function OrderPicker({ site, label, description, field }: {
  site: string; label: string; description: string; field: ReturnType<Form<string>['field']>;
}) {
  const { t } = useTranslation();
  const { data, error } = useOrdersOf(site);
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...field}
        label={label}
        description={description}
        placeholder={t('common.choose')}
        options={(data ?? []).map(({ id, number, vendor }) => ({ value: id, label: `${number} · ${vendor.name}` }))}
        onChange={(value) => field.onChange(value ?? '')}
        hasSearch
        hasClear
      />
    </>
  );
}
