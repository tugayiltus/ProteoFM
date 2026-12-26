import { DropdownMenu, DropdownMenuRadioGroup, DropdownMenuRadioItem } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { LanguageIcon } from '@heroicons/react/24/outline';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../i18n';
import { useChooseLanguage } from './useLanguage';

/** The choice of the language beside every page of a signed-in person. */
export function LanguageMenu() {
  const { t, i18n } = useTranslation();
  const choose = useChooseLanguage();
  const names = new Map<string, string>(LOCALES.map((locale) => [locale, t(`language.${locale}`)]));
  return (
    <DropdownMenu
      button={{
        label: t('language.current', { name: names.get(i18n.language) }),
        variant: 'ghost',
        size: 'sm',
        icon: <Icon icon={LanguageIcon} size="sm" />,
      }}
    >
      <DropdownMenuRadioGroup label={t('language.label')} value={i18n.language} onChange={choose}>
        {[...names].map(([locale, name]) => <DropdownMenuRadioItem key={locale} value={locale} label={name} />)}
      </DropdownMenuRadioGroup>
    </DropdownMenu>
  );
}
