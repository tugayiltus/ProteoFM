import { Banner } from '@astryxdesign/core/Banner';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { problemText } from '../../shell/problemText';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { OwnLooks } from './OwnLooks';
import { OwnSession } from './OwnSession';
import { OwnSessions } from './OwnSessions';
import { StartSharing } from './StartSharing';
import { Terms } from './Terms';
import { useSharingHere } from './here';
import { ownSharingQuery } from './sharing';
import { useSharingSteps } from './useSharingSteps';

/** The own position: what happens with it stands before the button that starts. */
export default function LocationSharingPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data, error } = useQuery(ownSharingQuery(orgId));
  const { here, isSending } = useSharingHere(orgId);
  const steps = useSharingSteps();
  // The pressed button often makes room for another one.
  useFocusAfter(steps.isGoing || steps.isHalting);
  const terms = data?.policy.terms;
  return (
    <Page title={t('nav.locationSharing')}>
      <ProblemBanner error={error} />
      <ProblemBanner error={steps.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      <Text>{t('sharing.ownHelp')}</Text>
      {data && !terms && <Banner role="status" status="info" container="card" title={t('sharing.off')} description={t('sharing.offHelp')} />}
      {data && terms && (
        <>
          <SettingsGroup title={t('sharing.what')} help={t('sharing.onlyVisible')}><Terms terms={terms} /></SettingsGroup>
          {here.problem && (
            <Banner role="alert" status="warning" container="card" title={t(`sharing.device.${here.problem}`)} description={t('sharing.byHand')} />
          )}
          {here.refusal && <Banner role="alert" status="warning" container="card" title={problemText(t, here.refusal)} />}
          {here.isLate && isSending && <Banner role="status" status="warning" container="card" title={t('sharing.late')} />}
          {data.session
            ? <OwnSession session={data.session} policyNumber={data.policy.number} isSending={isSending} steps={steps} />
            : <StartSharing shifts={data.shifts} isBusy={steps.isGoing} onStart={(shift) => steps.start(shift, data.policy.number)} />}
        </>
      )}
      <OwnSessions />
      <OwnLooks />
    </Page>
  );
}
