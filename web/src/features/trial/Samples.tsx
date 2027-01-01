import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Entitlement } from '../../api/entitlement';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useSignedIn } from '../../shell/useSignedIn';
import { useTrialDates } from '../../shell/useTrialDates';
import type { SampleItem, SampleRemoval, SampleSummary, useTrialChanges } from './trialChanges';

type Changes = ReturnType<typeof useTrialChanges>;
interface Props {
  administration: NonNullable<Entitlement['administration']>;
  state: Entitlement['state'];
  changes: Changes;
  /** Reads the state again, so that the question before the removal tells what is there now. */
  onRead: () => Promise<unknown>;
}

/** Where a sample that stayed can be opened. A category has no page of its own. */
const PAGES: Record<SampleItem['kind'], (id: string) => string> = {
  WorkOrder: (id) => `/work-orders/${id}`,
  Asset: (id) => `/assets/${id}`,
  Location: (id) => `/locations/${id}`,
  AssetCategory: () => '/admin/categories',
  Facility: (id) => `/locations/${id}`,
};

/** The samples of the organization, for the people who may add and remove them. */
export function Samples({ administration: { samples, canAddSamples }, state, changes: { add, remove }, onRead }: Props) {
  const { t } = useTranslation();
  const isRunning = state === 'Running';
  return (
    <SettingsGroup title={t('trial.samples')} help={t('trial.samplesHelp')}>
      {add.isSuccess && samples && <Done text={t('trial.added')} />}
      {remove.data && <Removal removal={remove.data} isBlocking={isRunning} />}
      {/* While samples are left, their own button shows the reason. */}
      {remove.error && !samples && (
        <>
          <ProblemBanner error={remove.error} />
          <HStack><Button label={t('common.retry')} onClick={() => remove.mutate()} /></HStack>
        </>
      )}
      {samples && (
        <Present
          samples={samples}
          isBlocking={isRunning}
          onRead={onRead}
          onRemove={() => {
            add.reset();
            return remove.mutateAsync();
          }}
        />
      )}
      <ProblemBanner error={add.error} />
      {!samples && !canAddSamples && state !== 'NotOffered' && <Text>{t('problem.trial_not_running')}</Text>}
      {canAddSamples && (
        <>
          <Text>{t('trial.addHelp')}</Text>
          <HStack>
            <Button
              label={t('trial.add')}
              isLoading={add.isPending}
              onClick={() => {
                remove.reset();
                add.mutate();
              }}
            />
          </HStack>
        </>
      )}
    </SettingsGroup>
  );
}

interface PresentProps { samples: SampleSummary; isBlocking: boolean; onRead: () => Promise<unknown>; onRemove: () => Promise<unknown> }

function Present({ samples, isBlocking, onRead, onRemove }: PresentProps) {
  const { t } = useTranslation();
  const { date } = useTrialDates(useSignedIn().organization.timeZone);
  const { records, withRecordedTime, createdAt, facilityId } = samples;
  const question = [
    t('trial.removeQuestion', { count: records }),
    t('trial.changesGoToo'),
    t('trial.timeGoesToo'),
    withRecordedTime > 0 ? t('trial.withTime', { count: withRecordedTime }) : t('trial.withoutTime'),
  ].join(' ');
  return (
    <>
      <VStack gap={1}>
        <Text>{t('trial.present', { count: records })}</Text>
        <Text color="secondary">{t('trial.addedOn', { date: date(createdAt) })}</Text>
        {isBlocking && <Text color="secondary">{t('trial.blocks')}</Text>}
      </VStack>
      {facilityId && <HStack><Button label={t('trial.openSite')} href={`/locations/${facilityId}`} /></HStack>}
      <ConfirmButton label={t('trial.remove')} question={question} beforeOpen={onRead} onConfirm={onRemove} />
    </>
  );
}

function Removal({ removal: { removed, kept }, isBlocking }: { removal: SampleRemoval; isBlocking: boolean }) {
  const { t } = useTranslation();
  const nothing = t(kept.length > 0 ? 'trial.nothingRemoved' : 'trial.noneLeft');
  return (
    <>
      <Done text={removed > 0 ? t('trial.removed', { count: removed }) : nothing} />
      {kept.length > 0 && (
        <VStack gap={2}>
          <Heading level={4} accessibilityLevel={3}>{t('trial.kept', { count: kept.length })}</Heading>
          <Text>{t('trial.keptHelp')}</Text>
          {isBlocking && <Text>{t('trial.keptBlocks')}</Text>}
          <List aria-label={t('trial.keptList')} hasDividers>
            {kept.map(({ kind, id, name }) => (
              <ListItem key={id} label={name} description={<Text type="supporting">{t(`trial.kind.${kind}`)}</Text>} href={PAGES[kind](id)} />
            ))}
          </List>
        </VStack>
      )}
    </>
  );
}
