import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isTrialOffered, useEntitlement, type Entitlement } from '../../api/entitlement';
import { NotFoundPage } from '../../shell/ErrorPages';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useTrialDates } from '../../shell/useTrialDates';
import { Samples } from './Samples';
import { useTrialChanges } from './trialChanges';

/** The state with what happens after the end, once that is known. */
const stateOf = ({ state, canWrite }: Entitlement) =>
  state === 'Ended' ? (canWrite ? 'EndedOpen' : 'EndedReadOnly') : state === 'NotOffered' ? 'Available' : state;

/** The trial of the organization: how long it runs, what its end means, and the samples. */
export default function TrialPage() {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const { data, error, refetch } = useEntitlement(orgId);
  const changes = useTrialChanges(orgId);
  if (!data) {
    return error
      ? <Page title={t('trial.title')}><ProblemBanner error={error} /></Page>
      : <Page title={t('trial.title')}><Spinner label={t('common.loading')} /></Page>;
  }

  // Samples can still be there after the operator has turned trials off. Then their removal is all that is left,
  // and its result has to stay on the page when no sample does.
  const hasRemoval = data.administration && (data.administration.samples || !changes.remove.isIdle);
  if (!isTrialOffered(data) && !hasRemoval) {
    return <NotFoundPage />;
  }

  return <OfferedTrial entitlement={data} changes={changes} onRead={() => refetch({ throwOnError: true })} />;
}

interface OfferedProps { entitlement: Entitlement; changes: ReturnType<typeof useTrialChanges>; onRead: () => Promise<unknown> }

function OfferedTrial({ entitlement, changes, onRead }: OfferedProps) {
  const { t } = useTranslation();
  const { administration, state } = entitlement;
  const { start, add, remove } = changes;
  useFocusAfter(start.isPending || add.isPending || remove.isPending);
  return (
    <Page title={t(isTrialOffered(entitlement) ? 'trial.title' : 'trial.samples')}>
      {isTrialOffered(entitlement) && (
        <>
          <SettingsGroup title={t('trial.period')}>
            <Period entitlement={entitlement} />
            <ProblemBanner error={start.error} />
            {administration?.canStart && (
              <HStack><Button label={t('trial.start')} variant="primary" isLoading={start.isPending} onClick={() => start.mutate()} /></HStack>
            )}
          </SettingsGroup>
          {state !== 'Continued' && <End entitlement={entitlement} />}
        </>
      )}
      {administration && <Samples administration={administration} state={state} changes={changes} onRead={onRead} />}
    </Page>
  );
}

function Period({ entitlement }: { entitlement: Entitlement }) {
  const { t } = useTranslation();
  const { timeZone } = useSignedIn().organization;
  const { date, lastDay, exact } = useTrialDates(timeZone);
  const { startedAt, endsAt, state, administration } = entitlement;
  return (
    <>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('trial.state')}>{t(`trial.${stateOf(entitlement)}`)}</MetadataListItem>
        {startedAt && <MetadataListItem label={t('trial.startedOn')}>{date(startedAt)}</MetadataListItem>}
        {endsAt && state !== 'Continued' && (
          <>
            <MetadataListItem label={t('trial.lastDay')}>{lastDay(endsAt)}</MetadataListItem>
            <MetadataListItem label={t('trial.endsAt')}>{exact(endsAt)}</MetadataListItem>
          </>
        )}
      </MetadataList>
      <Text>{t(`trial.${stateOf(entitlement)}Help`)}</Text>
      {state === 'Available' && (
        <Text>{administration ? t('trial.length', { count: administration.trialDays }) : t('trial.askAdministrator')}</Text>
      )}
    </>
  );
}

/** What the end means. While the trial runs, the server does not tell what the operator has chosen for the time after it. */
function End({ entitlement }: { entitlement: Entitlement }) {
  const { t } = useTranslation();
  const { lastDay } = useTrialDates(useSignedIn().organization.timeZone);
  const { state, canWrite, dataKeptUntil, administration } = entitlement;
  return (
    <SettingsGroup title={t('trial.end')}>
      <Text>{t('trial.nothingDeleted')}</Text>
      {state !== 'Ended' && <Text>{t('trial.operatorDecides')}</Text>}
      {state === 'Available' && administration && (
        <Text>
          {administration.keepDataDays === null ? t('trial.keepNoLimit') : t('trial.keepDays', { count: administration.keepDataDays })}
        </Text>
      )}
      {!canWrite && <Text>{t('trial.stillPossible')}</Text>}
      {dataKeptUntil && <Text>{t('trial.keptUntil', { date: lastDay(dataKeptUntil) })}</Text>}
      {administration?.contactUrl && <HStack><Button label={t('trial.contact')} href={administration.contactUrl} /></HStack>}
    </SettingsGroup>
  );
}
