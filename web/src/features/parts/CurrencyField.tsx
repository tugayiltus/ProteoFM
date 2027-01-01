import { Selector } from '@astryxdesign/core/Selector';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';

/** The currency of an amount, chosen from the codes that there are. A code that somebody types can be none at all. */
export function CurrencyField({ field: { onChange, value, ...field } }: { field: ReturnType<Form<string>['field']> }) {
  const { t, i18n } = useTranslation();
  const options = useMemo(() => {
    const names = new Intl.DisplayNames(i18n.language, { type: 'currency' });
    // A record can keep a code that this browser does not list.
    const codes = new Set([...(value ? [value] : []), ...Intl.supportedValuesOf('currency')]);
    return [...codes].map((code) => ({ value: code, label: `${code} · ${names.of(code)}` }));
  }, [i18n.language, value]);
  return (
    <Selector
      {...field}
      label={t('parts.currency')}
      placeholder={t('common.choose')}
      value={value || null}
      onChange={(code) => onChange(code ?? '')}
      options={options}
      hasSearch
      hasClear
    />
  );
}
