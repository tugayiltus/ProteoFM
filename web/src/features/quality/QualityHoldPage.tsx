import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { FindingTable } from '../findings/FindingTable';
import { RelatedWork } from '../findings/RelatedWork';
import { SafetyNotice } from '../inspections/SafetyNotice';
import { resultAddress } from '../inspections/results';
import { DecisionDialog } from './DecisionDialog';
import { IsolationDialog } from './IsolationDialog';
import { HOLD_COLORS, HOLDS_ADDRESS, useHold, type QualityHoldItem } from './holds';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

/** The work that sets the batch apart and the confirmation of a person. The end of the work confirms nothing. */
function Isolation({ hold, onConfirm }: { hold: QualityHoldItem; onConfirm: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { isolation, isolationWork, mayConfirmIsolation, timeZone } = hold;
  return (
    <SettingsGroup title={t('qualityHolds.isolation')} help={t('qualityHolds.isolationHelp')}>
      {isolationWork && (
        <VStack gap={1}>
          <Text type="label">{t('qualityHolds.isolationWork')}</Text>
          <RelatedWork work={isolationWork} />
        </VStack>
      )}
      {isolation
        ? (
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('qualityHolds.where')}>{isolation.place}</MetadataListItem>
            {isolation.note && <MetadataListItem label={t('fieldWork.note')}><Text style={WRITTEN}>{isolation.note}</Text></MetadataListItem>}
            <MetadataListItem label={t('qualityHolds.confirmedBy')}>
              {`${isolation.confirmedByName ?? t('workPage.formerMember')}, ${dateTimeIn(timeZone, isolation.confirmedAt)}`}
            </MetadataListItem>
          </MetadataList>
        )
        : <Text color="secondary">{t('qualityHolds.notConfirmed')}</Text>}
      {mayConfirmIsolation && <HStack><Button label={t('qualityHolds.confirm')} onClick={onConfirm} /></HStack>}
    </SettingsGroup>
  );
}

function Decision({ hold, onDecide }: { hold: QualityHoldItem; onDecide: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { decision, mayDecide, timeZone } = hold;
  return (
    <SettingsGroup title={t('qualityHolds.decision')} help={t('qualityHolds.decisionHelp')}>
      {decision
        ? (
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('qualityHolds.decision')}>
              <Badge variant={HOLD_COLORS[decision.outcome]} label={t(`qualityHolds.state.${decision.outcome}`)} />
            </MetadataListItem>
            <MetadataListItem label={t('approvals.reason')}><Text style={WRITTEN}>{decision.reason}</Text></MetadataListItem>
            <MetadataListItem label={t('qualityHolds.decidedBy')}>
              {`${decision.decidedByName ?? t('workPage.formerMember')}, ${dateTimeIn(timeZone, decision.decidedAt)}`}
            </MetadataListItem>
          </MetadataList>
        )
        : <Text color="secondary">{t(mayDecide ? 'qualityHolds.undecided' : 'qualityHolds.waits')}</Text>}
      {mayDecide && <HStack><Button label={t('qualityHolds.decide')} variant="primary" onClick={onDecide} /></HStack>}
    </SettingsGroup>
  );
}

/** What is held, where and since when. */
function Facts({ hold }: { hold: QualityHoldItem }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack><Badge variant={HOLD_COLORS[hold.state]} label={t(`qualityHolds.state.${hold.state}`)} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('qualityHolds.batch')}>{hold.batch ?? t('qualityHolds.noBatch')}</MetadataListItem>
        <MetadataListItem label={t('qualityHolds.product')}>{hold.product ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('members.site')}>{hold.facilityName}</MetadataListItem>
        <MetadataListItem label={t('qualityHolds.since')}>{`${dateTimeIn(hold.timeZone, hold.openedAt)} (${hold.timeZone})`}</MetadataListItem>
        <MetadataListItem label={t('inspections.one')}>
          <Link href={resultAddress(hold.inspectionId)}>{t('inspectionResult.title')}</Link>
        </MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

function Hold({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useHold(id);
  const [dialog, setDialog] = useState<'isolation' | 'decision' | null>(null);
  const hold = data?.hold;
  // The button that was pressed is gone after the change.
  useFocusAfter(hold?.mayConfirmIsolation ?? false);
  useFocusAfter(hold?.mayDecide ?? false);
  const batch = hold?.batch ?? t('qualityHolds.noBatch');
  const close = () => setDialog(null);
  return (
    <Page
      title={hold ? t('qualityHolds.of', { batch }) : t('qualityHolds.one')}
      actions={<Link href={HOLDS_ADDRESS}>{t('nav.qualityHolds')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && hold && (
        <VStack gap={6}>
          <SafetyNotice />
          <DetailColumns facts={<Facts hold={hold} />}>
            <Isolation hold={hold} onConfirm={() => setDialog('isolation')} />
            <Decision hold={hold} onDecide={() => setDialog('decision')} />
            <SettingsGroup title={t('findings.title')}>
              {data.findings.length > 0
                ? <FindingTable label={t('findings.title')} items={data.findings} />
                : <Text color="secondary">{t('inspectionResult.noFindings')}</Text>}
            </SettingsGroup>
          </DetailColumns>
        </VStack>
      )}
      {dialog === 'isolation' && <IsolationDialog id={id} batch={batch} onClose={close} />}
      {hold && dialog === 'decision' && <DecisionDialog id={id} batch={batch} isIsolated={hold.isolation !== null} onClose={close} />}
    </Page>
  );
}

/** One held batch: why it is held, where it stands and what was decided. */
export default function QualityHoldPage() {
  const { id = '' } = useParams();
  return <Hold key={id} id={id} />;
}
