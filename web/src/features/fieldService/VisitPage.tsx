import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, placeName } from '../assets/assets';
import { myJobAddress } from '../workOrders/fulfilment';
import { workOrderAddress } from '../workOrders/workOrders';
import { CloseVisitDialog } from './CloseVisitDialog';
import { VisitBadge } from './VisitList';
import { StepOutcomeBanners, VisitStepForm, type StepOutcome } from './VisitStepForm';
import { FIELD_SERVICE_ADDRESS, useVisit, type VisitItem, type VisitStep } from './fieldService';
import { useMeasures } from './useMeasures';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

/** The step that the person of the visit can take now. */
const NEXT_STEP: Partial<Record<VisitItem['state'], VisitStep>> = { Planned: 'Arrive', Arrived: 'Finish' };

function Facts({ visit }: { visit: VisitItem }) {
  const { t } = useTranslation();
  const { dateTimeIn, timeZone: ownZone } = useDates();
  const { span } = useMeasures();
  const { work: seen, state, personName, plannedStartAt, plannedEndAt, arrivedAt, finishedAt, minutes, note, closedAt, closedByName, closing, closeReason } = visit;
  const zone = seen?.work.timeZone ?? ownZone;
  const at = (instant: string) => dateTimeIn(zone, instant);
  return (
    <SettingsGroup title={t('fieldService.visit')} help={t('fieldService.visitHelp')}>
      <HStack><VisitBadge state={state} /></HStack>
      {closing === 'AccessLost' && <Text>{t('fieldService.accessLost')}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        {personName && <MetadataListItem label={t('members.person')}>{personName}</MetadataListItem>}
        <MetadataListItem label={t('fieldService.planned')}>{t('workforce.fromTo', { from: at(plannedStartAt), to: at(plannedEndAt) })}</MetadataListItem>
        {arrivedAt && <MetadataListItem label={t('fieldService.arrivedAt')}>{at(arrivedAt)}</MetadataListItem>}
        {finishedAt && <MetadataListItem label={t('fieldService.finishedAt')}>{at(finishedAt)}</MetadataListItem>}
        {minutes !== null && <MetadataListItem label={t('fieldService.onSite')}>{span(minutes)}</MetadataListItem>}
        {note && <MetadataListItem label={t('fieldService.visitNote')}><Text style={WRITTEN}>{note}</Text></MetadataListItem>}
        {closedAt && <MetadataListItem label={t('fieldService.closedAt')}>{at(closedAt)}</MetadataListItem>}
        {closedByName && <MetadataListItem label={t('fieldService.closedBy')}>{closedByName}</MetadataListItem>}
        {closeReason && <MetadataListItem label={t('approvals.reason')}><Text style={WRITTEN}>{closeReason}</Text></MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Where({ visit: { work: seen, isMine } }: { visit: VisitItem }) {
  const { t } = useTranslation();
  const { point } = useMeasures();
  if (!seen) {
    return null;
  }

  const { work, placeNote, point: fault } = seen;
  return (
    <SettingsGroup title={t('fieldService.wayThere')}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.number')}>{work.number}</MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(work.place)}</MetadataListItem>
        {work.asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, work.asset).label}</MetadataListItem>}
        {placeNote && <MetadataListItem label={t('fieldService.placeNote')}><Text style={WRITTEN}>{placeNote}</Text></MetadataListItem>}
        {fault && <MetadataListItem label={t('fieldService.faultPoint')}>{point(fault)}</MetadataListItem>}
      </MetadataList>
      <HStack>
        <Link href={isMine ? myJobAddress(work.id) : workOrderAddress(work.id)}>{t(isMine ? 'fieldWork.open' : 'fieldWork.openWorkOrder')}</Link>
      </HStack>
    </SettingsGroup>
  );
}

/** Which positions the server keeps. Only the person whom they are about reads this. */
function OwnPositions({ kept }: { kept: NonNullable<VisitItem['keptPositions']> }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('fieldService.ownPositions')} help={t('fieldService.ownPositionsHelp')}>
      <Text>{kept.length === 0 ? t('fieldService.noneKept') : kept.filter((step) => step !== null).map((step) => t(`fieldService.keptAt.${step}`)).join(', ')}</Text>
    </SettingsGroup>
  );
}

function Visit({ visit }: { visit: VisitItem }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [outcome, setOutcome] = useState<StepOutcome | null>(null);
  const [isClosing, setIsClosing] = useState(false);
  const [isClosed, setIsClosed] = useState(false);
  useFocusAfter(isClosing);
  const { work: seen, state, isMine, keptPositions } = visit;
  const step = isMine && seen ? NEXT_STEP[state] : undefined;
  const canClose = !isMine && state === 'Arrived' && seen !== null && isAllowedIn(account, 'ManageWorkOrders', seen.work.facilityId);
  // The button of a step goes away with the step, a moment after the answer, and so does the one that ends the visit.
  useFocusAfter(step === 'Arrive');
  useFocusAfter(step === 'Finish');
  useFocusAfter(canClose);
  return (
    <VStack gap={6}>
      {outcome && <StepOutcomeBanners outcome={outcome} />}
      {isClosed && <Done text={t('common.saved')} />}
      {!seen && <Text>{t('fieldService.hiddenWorkHelp')}</Text>}
      <DetailColumns rest={<Facts visit={visit} />}>
        {step && <VisitStepForm key={step} visit={visit} step={step} onDone={setOutcome} />}
        {canClose && <HStack><Button label={t('fieldService.closeVisit')} onClick={() => setIsClosing(true)} /></HStack>}
        <Where visit={visit} />
        {isMine && keptPositions && <OwnPositions kept={keptPositions} />}
      </DetailColumns>
      {isClosing && <CloseVisitDialog visit={visit} onDone={() => setIsClosed(true)} onClose={() => setIsClosing(false)} />}
    </VStack>
  );
}

/** One visit: for its person the two steps, for everybody else what is known of it. It never ends the work. */
export default function VisitPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const { data, error } = useVisit(id);
  return (
    <Page
      title={data?.work?.work.title ?? t('fieldService.visit')}
      actions={<Link href={address.carryTo(FIELD_SERVICE_ADDRESS, {})}>{t('fieldService.back')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Visit key={id} visit={data} />}
    </Page>
  );
}
