import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isLocale, LOCALES, type Locale } from '../../i18n';

/** The language of the texts of a ready form. The interface keeps its own one. */
export function FormLanguage({ value, onChange }: { value: Locale; onChange: (language: Locale) => void }) {
  const { t } = useTranslation();
  return (
    <Selector
      label={t('procedures.formLanguage')}
      value={value}
      options={LOCALES.map((locale) => ({ value: locale, label: t(`language.${locale}`) }))}
      onChange={(locale: string) => isLocale(locale) && onChange(locale)}
    />
  );
}
