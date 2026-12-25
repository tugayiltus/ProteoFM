import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../api/queries';

/** Says after a lost connection that nothing is confirmed, and that sending again is safe. Only for changes sent with `sendOnce`. */
export function Unconfirmed({ error }: { error: unknown }) {
  const { t } = useTranslation();
  return isPassing(error) ? <Banner status="warning" container="card" title={t('fieldWork.unconfirmed')} /> : null;
}
