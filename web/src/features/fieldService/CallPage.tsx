import { Badge } from '@astryxdesign/core/Badge';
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
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, placeName, useOrgId } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import { CancelDialog } from '../workOrders/CancelDialog';
import { Comments } from '../workOrders/Comments';
import { ReviewActions } from '../workOrders/ReviewActions';
import { useSendWork } from '../workOrders/fulfilment';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, workOrderAddress, type WorkOrderDetails } from '../workOrders/workOrders';
import { firstTimeOn, useToday } from '../workforce/schedule';
import { CallHoldDialog } from './CallHoldDialog';
import { PlanVisitDialog } from './PlanVisitDialog';
import { ReassignDialog } from './ReassignDialog';
import { VisitList } from './VisitList';
import { FIELD_SERVICE_ADDRESS, useCall, useVisitsOf, type ServiceCallDetails } from './fieldService';
import { useMeasures } from './useMeasures';

const ENDED: readonly WorkOrderDetails['status'][] = ['PendingReview', 'Closed', 'Cancelled'];

/** Who called. The number stands on this page only, and only for somebody who plans the work of the site. */
function Caller({ call: { call, source } }: { call: ServiceCallDetails }) {
  const { t } = useTranslation();
  const { point } = useMeasures();
  return (
    <SettingsGroup title={t('fieldService.caller')}>
      <MetadataList>
        <MetadataListItem label={t('fieldService.source')}>{t(`fieldService.sources.${source}`)}</MetadataListItem>
        {call && <MetadataListItem label={t('fieldService.callerName')}>{call.callerName}</MetadataListItem>}
        {call?.hasPhone && (
          <MetadataListItem label={t('fieldService.phone')}>
            {call.callerPhone ? <Link href={`tel:${call.callerPhone}`}>{call.callerPhone}</Link> : t('fieldService.phoneHidden')}
          </MetadataListItem>
        )}
        {call?.department && <MetadataListItem label={t('fieldService.callerDepartment')}>{call.department.name}</MetadataListItem>}
        {call?.documentNumber && <MetadataListItem label={t('fieldService.documentNumber')}>{call.documentNumber}</MetadataListItem>}
        {call?.placeNote && <MetadataListItem label={t('fieldService.placeNote')}>{call.placeNote}</MetadataListItem>}
        {call?.point && <MetadataListItem label={t('fieldService.faultPoint')}>{point(call.point)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Work({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { status, timeZone, asset, dueAt, assignee, team, department } = workOrder;
  return (
    <SettingsGroup title={t('workOrders.what')}>
      <HStack gap={1} wrap="wrap">
        <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
        {workOrder.isSample && <SampleMark />}
      </HStack>
      {workOrder.cancelReason && <Text>{workOrder.cancelReason}</Text>}
      <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{workOrder.description}</Text>
      <MetadataList>
        <MetadataListItem label={t('requests.number')}>{workOrder.number}</MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(workOrder.place)}</MetadataListItem>
        {asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, asset).label}</MetadataListItem>}
        <MetadataListItem label={t('approvals.workType')}>{typeName(t, workOrder.workType)}</MetadataListItem>
        <MetadataListItem label={t('requestCategories.priority')}>{t(`priority.${workOrder.priority}`)}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{dueAt ? `${dateTimeIn(timeZone, dueAt)} (${timeZone})` : '–'}</MetadataListItem>
        <MetadataListItem label={t('approvals.person')}>{assignee?.name ?? t('people.nobody')}</MetadataListItem>
        {team && <MetadataListItem label={t('approvals.team')}>{team.name}</MetadataListItem>}
        {department && <MetadataListItem label={t('departments.department')}>{department.name}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Visits({ workOrder, onPlan }: { workOrder: WorkOrderDetails; onPlan: (() => void) | null }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useVisitsOf(workOrder.id);
  return (
    <SettingsGroup title={t('fieldService.visits')} help={t('fieldService.visitsHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('fieldService.noVisits')}</Text>}
      {data && data.length > 0 && <VisitList label={t('fieldService.visits')} visits={data} timeZone={workOrder.timeZone} address={address} />}
      {onPlan && <HStack><Button label={t('fieldService.planVisit')} onClick={onPlan} /></HStack>}
    </SettingsGroup>
  );
}

/** Lets paused work go on. It starts no timer: whoever does the work starts it. */
function useContinue({ id, version }: Pick<WorkOrderDetails, 'id' | 'version'>, onDone: () => void) {
  const orgId = useOrgId();
  const send = useSendWork();
  return useMutation({
    mutationFn: () => {
      const body = { version };
      return send([orgId, id, 'call-continue', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/service-calls/{id}/continue', { params: { path: { orgId, id } }, body, headers }))
      ));
    },
    onSuccess: onDone,
  });
}

function Call({ call }: { call: ServiceCallDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { work: workOrder, canHold, canContinue } = call;
  const { facilityId, timeZone } = workOrder;
  const today = useToday(timeZone);
  const [open, setOpen] = useState<'reassign' | 'hold' | 'cancel' | 'visit' | null>(null);
  const [done, setDone] = useState<string | null>(null);
  const goOn = useContinue(workOrder, () => setDone(t('common.saved')));
  useFocusAfter(open !== null || goOn.isPending);
  const ask = (next: NonNullable<typeof open>) => {
    setDone(null);
    goOn.reset();
    setOpen(next);
  };
  const close = () => setOpen(null);
  const saved = () => setDone(t('common.saved'));
  const canPlan = isAllowedIn(account, 'ManageWorkOrders', facilityId) && !ENDED.includes(workOrder.status);
  return (
    <VStack gap={6}>
      {done && <Done text={done} />}
      <ProblemBanner error={goOn.error} />
      <Unconfirmed error={goOn.error} />
      <HStack gap={2} wrap="wrap">
        {workOrder.canAssign && <Button label={t('fieldService.reassign')} onClick={() => ask('reassign')} />}
        {canHold && <Button label={t('fieldWork.hold')} onClick={() => ask('hold')} />}
        {canContinue && (
          <Button
            label={t('fieldWork.resume')}
            isLoading={goOn.isPending}
            onClick={() => {
              setDone(null);
              goOn.mutate();
            }}
          />
        )}
        {workOrder.canCancel && <Button label={t('workOrders.cancel')} onClick={() => ask('cancel')} />}
      </HStack>
      <ReviewActions workOrder={workOrder} isCurrent />
      <Caller call={call} />
      <Work workOrder={workOrder} />
      <Visits workOrder={workOrder} onPlan={canPlan ? () => ask('visit') : null} />
      <Comments workOrder={workOrder} />
      {open === 'reassign' && <ReassignDialog workOrder={workOrder} onDone={saved} onClose={close} />}
      {open === 'hold' && <CallHoldDialog workOrder={workOrder} onDone={saved} onClose={close} />}
      {open === 'cancel' && <CancelDialog workOrder={workOrder} onClose={close} />}
      {open === 'visit' && (
        <PlanVisitDialog
          work={workOrder}
          site={facilityId}
          timeZone={timeZone}
          start={firstTimeOn(today, undefined, timeZone)}
          onDone={(title) => setDone(t('fieldService.visitPlanned', { work: title }))}
          onClose={close}
        />
      )}
    </VStack>
  );
}

/** One call: who called, what is to do, who goes there. The way back finds the list as it was. */
export default function CallPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const { data, error } = useCall(id);
  return (
    <Page
      title={data?.work.title ?? t('fieldService.call')}
      actions={(
        <>
          {data && <Link href={workOrderAddress(id)}>{t('fieldWork.openWorkOrder')}</Link>}
          <Link href={address.carryTo(FIELD_SERVICE_ADDRESS, {})}>{t('fieldService.back')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Call key={id} call={data} />}
    </Page>
  );
}
