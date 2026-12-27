import { useTranslation } from 'react-i18next';
import en from '../../i18n/locales/en.json';

type Reason = keyof typeof en.workflows.rules.refusal;

const isKnown = (key: string): key is Reason => key in en.workflows.rules.refusal;

/** Says why an action was refused. The code comes from the same checks that a person meets. */
export function useRefusal() {
  const { t } = useTranslation();
  return (code: string | null | undefined) => {
    const key = code?.replaceAll('.', '_') ?? '';
    return t(`workflows.rules.refusal.${isKnown(key) ? key : 'unknown'}`);
  };
}
