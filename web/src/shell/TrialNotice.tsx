import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import type { Entitlement } from '../api/entitlement';
import { useTrialDates } from './useTrialDates';

/** One quiet line above every page. */
export function TrialNotice({ entitlement: { state, endsAt }, timeZone }: { entitlement: Entitlement; timeZone: string }) {
  const { t } = useTranslation();
  const { lastDay } = useTrialDates(timeZone);
  return (
    <Banner
      role="status"
      status="info"
      container="section"
      title={state === 'Running' && endsAt ? t('trial.runsUntil', { date: lastDay(endsAt) }) : t('problem.trial_ended')}
      endContent={<Button label={t('trial.about')} variant="ghost" size="sm" href="/trial" />}
    />
  );
}
