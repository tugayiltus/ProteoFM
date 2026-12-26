import { useTranslation } from 'react-i18next';
import { fieldsAsking } from './conditions';
import type { Definition } from './definition';

interface Removal {
  fieldIds: string[];
  /** Set when only this option of the field goes. */
  optionId?: string;
  /** How many fields go with a section. */
  count?: number;
}

/** What a person has to know before something is removed. Null means that nothing is lost by it, so nobody is asked. */
export function useRemovalQuestion(definition: Definition) {
  const { t } = useTranslation();
  return ({ fieldIds, optionId, count = 0 }: Removal): string | null => {
    const names = fieldsAsking(definition, fieldIds, optionId).map(({ label }) => label.trim() || t('procedures.unnamedField')).join(', ');
    const parts = [count > 0 && t('procedures.removal.fields', { count }), names && t('procedures.removal.asked', { names })].filter(Boolean);
    return parts.length > 0 ? parts.join(' ') : null;
  };
}
