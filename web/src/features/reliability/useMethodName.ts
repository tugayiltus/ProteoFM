import { useTranslation } from 'react-i18next';

/** The methods of the server that have a name in the languages of the product. */
const METHODS = {
  comparison_with_own_past: 'ownPast', half_time_between_failures: 'halfTime', day_before_failure_against_normal_days: 'dayBefore',
} as const;

const isKnown = (method: string): method is keyof typeof METHODS => method in METHODS;

/** A method and its version in words. A method that this client does not know yet keeps the name that the server gives it. */
export function useMethodName() {
  const { t } = useTranslation();
  return (method: string, version: number) => (
    t('risks.methodVersion', { name: isKnown(method) ? t(`risks.${METHODS[method]}`) : method, version })
  );
}
