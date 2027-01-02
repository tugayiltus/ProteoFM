import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, placeName } from '../assets/assets';
import { roundAddress as cleaningRoundAddress } from '../cleaning/rounds';
import { ComplianceDocuments } from '../compliance/ComplianceDocuments';
import { InspectionFindings } from '../findings/InspectionFindings';
import { ExplainLink } from '../insights/ExplainLink';
import { InsightNotes } from '../insights/InsightNotes';
import { allFields } from '../procedures/definition';
import { readLabel } from '../procedures/readPart';
import { patrolAddress } from '../security/patrols';
import { InstructionNotices } from '../translations/InstructionNotices';
import { useInstruction } from '../translations/useInstruction';
import { workOrderAddress } from '../workOrders/workOrders';
import { CancelInspectionDialog } from './CancelInspectionDialog';
import { InspectionForm } from './InspectionForm';
import { InspectionPrint } from './InspectionPrint';
import { InspectionReading } from './InspectionReading';
import { Result } from './Result';
import {
  INSPECTIONS_ADDRESS, STATUS_COLORS, useInspection, useInspectionChanges, useInspectionForm, type InspectionDetails, type QuestionForm,
} from './inspections';
import { resultAddress } from './results';
import { roundAddress } from './rounds';
import { useAnswerQueue } from './useAnswerQueue';

/** Where the round of an inspection is shown. Cleaning and patrols have pages of their own. */
function addressOfRound({ isCleaningRound, isPatrolRound }: InspectionDetails['item'], roundId: string) {
  if (isPatrolRound) {
    return patrolAddress(roundId);
  }

  return isCleaningRound ? cleaningRoundAddress(roundId) : roundAddress(roundId);
}

/** What is inspected, by whom and when. */
function Facts({ inspection: { item, handedInByName, cancelledAt, cancelReason } }: { inspection: InspectionDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { status, isLate, work, lastControlOf, path, asset, assigneeName, dueAt, startedAt, handedInAt, timeZone } = item;
  const time = (instant: string | null) => (instant ? `${dateTimeIn(timeZone, instant)} (${timeZone})` : '–');
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack gap={1} wrap="wrap">
        <Badge variant={STATUS_COLORS[status]} label={t(`inspections.states.${status}`)} />
        {isLate && <Badge variant="error" label={t('inspections.states.Late')} />}
      </HStack>
      {cancelReason && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{cancelReason}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        {work && (
          <MetadataListItem label={t('inspections.work')}>
            <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link>
          </MetadataListItem>
        )}
        {lastControlOf && (
          <MetadataListItem label={t('checks.lastControlOf')}>
            <Link href={workOrderAddress(lastControlOf.id)}>{`${lastControlOf.number} ${lastControlOf.title}`}</Link>
          </MetadataListItem>
        )}
        <MetadataListItem label={t('requests.place')}>{placeName(path)}</MetadataListItem>
        {asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, asset).label}</MetadataListItem>}
        <MetadataListItem label={t('inspections.filledBy')}>{assigneeName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{time(dueAt)}</MetadataListItem>
        <MetadataListItem label={t('inspections.timeIn')}>{time(startedAt)}</MetadataListItem>
        {status === 'HandedIn' && <MetadataListItem label={t('inspections.timeOut')}>{time(handedInAt)}</MetadataListItem>}
        {status === 'HandedIn' && <MetadataListItem label={t('inspections.handedInBy')}>{handedInByName ?? '–'}</MetadataListItem>}
        {cancelledAt && <MetadataListItem label={t('inspections.cancelledAt')}>{time(cancelledAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

/** The button with which the technician begins an inspection that somebody planned. */
function Start({ inspection: { id, version } }: { inspection: InspectionDetails }) {
  const { t } = useTranslation();
  const { orgId, send } = useInspectionChanges(id);
  const start = useMutation({
    mutationFn: () => send(['start', version], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/start', { params: { path: { orgId, id } }, body: { version }, headers }))
    )),
  });
  return (
    <VStack gap={2}>
      <ProblemBanner error={start.error} />
      <Unconfirmed error={start.error} />
      <Text>{t('inspections.startHelp')}</Text>
      <HStack><Button label={t('inspections.start')} variant="primary" isLoading={start.isPending} onClick={() => start.mutate()} /></HStack>
    </VStack>
  );
}

/** An inspection before its start, after it was handed in or for somebody who does not fill it in. */
function ReadOnly({ inspection, form, answers }: { inspection: InspectionDetails; form: QuestionForm; answers: ReturnType<typeof useAnswerQueue> }) {
  const { t } = useTranslation();
  const instruction = useInstruction(form);
  const { read } = instruction;
  const { status, work } = inspection.item;
  const lost = allFields(form.definition).filter(({ id }) => answers.drafts[id]);
  return (
    <VStack gap={6}>
      {lost.length > 0 && (
        <Banner
          status="warning"
          container="card"
          title={t('inspections.closedUnsaved', { questions: lost.map((field) => readLabel(field, read).text).join(', ') })}
          endContent={(
            <ConfirmButton
              label={t('inspections.save.giveUp')}
              question={t('inspections.save.giveUpAll', { count: lost.length })}
              onConfirm={() => {
                lost.forEach(({ id }) => { answers.queue.drop(id); });
                return Promise.resolve();
              }}
            />
          )}
        />
      )}
      {inspection.canStart && <Start inspection={inspection} />}
      {status === 'Open' && !inspection.canStart && (
        <Text color="secondary">{t(work ? 'inspections.onlyInProgress' : 'inspections.onlyAssignee')}</Text>
      )}
      <InstructionNotices instruction={instruction} />
      {status === 'HandedIn' && <Result inspection={inspection} form={form} read={read} />}
      <InspectionReading inspection={inspection} form={form} read={read} />
    </VStack>
  );
}

/** The questions of an inspection: to fill in for its technician, to read for everybody else. */
function Contents({ inspection, form }: { inspection: InspectionDetails; form: QuestionForm }) {
  const answers = useAnswerQueue(inspection.id);
  // The button that handed the inspection in, or that began it, is gone afterwards.
  useFocusAfter(inspection.canAnswer);
  useFocusAfter(inspection.canStart);
  return inspection.canAnswer
    ? <InspectionForm inspection={inspection} form={form} answers={answers} />
    : <ReadOnly inspection={inspection} form={form} answers={answers} />;
}

function Inspection({ id }: { id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useInspection(id);
  const form = useInspectionForm(id);
  const [isCancelling, setIsCancelling] = useState(false);
  const problem = error ?? form.error;
  return (
    <Page
      title={data?.item.procedure.title ?? t('inspections.one')}
      actions={(
        <>
          {data?.canCancel && <Button label={t('inspections.cancel')} onClick={() => setIsCancelling(true)} />}
          {data && <ExplainLink subject={{ inspectionId: id }} isAllowed={isAllowedIn(account, 'ManageWorkOrders', data.item.facilityId)} />}
          {/* The next step of somebody who walks a round, so it stays in sight on a phone. */}
          {data?.item.roundId && (
            <Link href={addressOfRound(data.item, data.item.roundId)}>{t('inspectionRounds.back')}</Link>
          )}
          <MoreActions
            items={[
              data?.item.status === 'HandedIn' && { label: t('inspectionResult.open'), href: resultAddress(id) },
              { label: t('inspections.all'), href: INSPECTIONS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <ProblemBanner error={problem} />
      {!(data && form.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <Facts inspection={data} />
          {form.data && <Contents inspection={data} form={form.data} />}
          {data.item.status === 'HandedIn' && (
            <>
              <InspectionFindings inspectionId={id} />
              <ComplianceDocuments source={{ inspectionId: id }} />
            </>
          )}
          <InsightNotes source={{ inspectionId: id }} />
          <InspectionPrint id={id} />
        </VStack>
      )}
      {data && isCancelling && <CancelInspectionDialog inspection={data} onClose={() => setIsCancelling(false)} />}
    </Page>
  );
}

/** One inspection. Another address is another inspection, so nothing of the one before stays. */
export default function InspectionPage() {
  const { id = '' } = useParams();
  return <Inspection key={id} id={id} />;
}
