import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import { useLive } from './usePresenceSync';

/** Says that new messages do not arrive by themselves at the moment. What was missed comes when the connection is back. */
export function ConnectionNotice() {
  const { t } = useTranslation();
  return useLive().isAway
    ? <Banner role="status" status="warning" container="card" title={t('messages.away')} description={t('messages.awayHelp')} />
    : null;
}
