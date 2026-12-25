import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../api/queries';

interface Props {
  error: unknown;
  /** Whether the same change can still be sent. Otherwise only the page can tell what became of it. */
  canRepeat?: boolean;
}

/** Says after a lost connection that nothing is confirmed. Only for changes sent with `sendOnce`, because they can be repeated safely. */
export function Unconfirmed({ error, canRepeat = true }: Props) {
  const { t } = useTranslation();
  return isPassing(error)
    ? <Banner status="warning" container="card" title={t(canRepeat ? 'fieldWork.unconfirmed' : 'fieldWork.unconfirmedEnded')} />
    : null;
}
