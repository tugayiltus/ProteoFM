import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';

/** Says what the server names as `inspection.no_safety_decision`: nothing here decides that a product is safe. */
export function SafetyNotice() {
  const { t } = useTranslation();
  return <Banner status="info" container="card" title={t('inspectionNotice.no_safety_decision')} />;
}
