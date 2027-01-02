import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, assetEntry, placeName } from '../assets/assets';
import { WorkRecording } from '../assistance/WorkRecording';
import { ComplianceDocuments } from '../compliance/ComplianceDocuments';
import { WorkLastControls } from '../controls/WorkLastControls';
import { WorkCosts } from '../costs/WorkCosts';
import { FieldConditions } from '../fieldRules/FieldConditions';
import { WorkFindings } from '../findings/WorkFindings';
import { WorkInspection } from '../inspections/WorkInspection';
import { WorkMaterials } from '../parts/WorkMaterials';
import { WorkParts } from '../parts/WorkParts';
import { WorkPermits } from '../permits/WorkPermits';
import { PurchaseNeeds } from '../purchasing/PurchaseNeeds';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { ApprovalSteps } from '../requests/ApprovalSteps';
import { Photos } from '../requests/Photos';
import { TranslatedText } from '../translations/TranslatedText';
import { WorkVendor } from '../vendors/WorkVendor';
import { typeName } from '../workCatalog/workCatalog';
import { AssignDialog } from './AssignDialog';
import { CancelDialog } from './CancelDialog';
import { ClaimButton } from './ClaimButton';
import { Comments } from './Comments';
import { DependentWork } from './DependentWork';
import { Recurrence } from './Recurrence';
import { ReviewActions } from './ReviewActions';
import { SupportRequests } from './SupportRequests';
import { WorkBlockers } from './WorkBlockers';
import { WorkPdf } from './WorkPdf';
import { WorkProcedure } from './WorkProcedure';
import { WorkProgress } from './WorkProgress';
import { WorkStages } from './WorkStages';
import { myJobAddress } from './fulfilment';
import { useStatusName } from './useStatusName';
import {
  editWorkOrderAddress, STATUS_COLORS, useWorkOrder, useWorkOrderHistory, WORK_ORDERS_ADDRESS,
  workOrderAction, type WorkOrderDetails, type WorkOrderHistoryItem,
} from './workOrders';

const CELL_WIDTH = 140;
/** The events that can take something from one person to another. */
const MOVES = new Set([
  'work_order.assigned', 'work_order.scheduled', 'work_order.booking_moved', 'work_order.handed_over',
  'work_order.assigned_automatically', 'request.step_passed_on',
]);

/** Who had the work and who got it. Whoever took it out of a queue already stands beside it. */
function Move({ item: { action, fromName, toName } }: { item: WorkOrderHistoryItem }) {
  const { t } = useTranslation();
  if (!MOVES.has(action) || (!fromName && !toName)) {
    return null;
  }

  const text = fromName && toName ? 'movedFromTo' : toName ? 'movedTo' : 'movedFrom';
  return <Text color="secondary">{t(`workOrders.${text}`, { from: fromName, to: toName })}</Text>;
}

function History({ id, isGuest }: { id: string; isGuest: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = useWorkOrderHistory(id, page);
  return (
    <SettingsGroup title={t('assets.history')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <RecordTable<WorkOrderHistoryItem & Record<string, unknown>>
          aria-label={t('assets.history')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'action', header: t('assets.change'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (item) => (
                <VStack>
                  <Text>{t(`workOrders.${workOrderAction(item.action)}`)}</Text>
                  <Move item={item} />
                </VStack>
              ),
            },
            {
              key: 'actorName', header: t('members.person'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ action, actorName }) => <Text>{actorName ?? (isGuest && action === 'request.created' ? t('approvals.guest') : '–')}</Text>,
            },
            {
              key: 'occurredAt', header: t('assets.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ occurredAt }) => <Text>{dateTime(occurredAt)}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: t('assets.history') })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </SettingsGroup>
  );
}

/** Everything that is known about one work order. The page of the technician shows it too. */
export function Details({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTime, dateTimeIn } = useDates();
  const account = useSignedIn();
  const { status, facilityId, timeZone, asset, category, dueAt, estimateMinutes, assignee, team, department, files } = workOrder;
  const permitsTitle = useRef<HTMLHeadingElement>(null);
  const supportTitle = useRef<HTMLHeadingElement>(null);
  return (
    <VStack gap={6}>
      <WorkBlockers
        workOrder={workOrder}
        onShowPermits={() => permitsTitle.current?.focus()}
        onShowSupport={() => supportTitle.current?.focus()}
      />
      <DetailColumns
        facts={(
          <SettingsGroup title={t('requests.status')}>
            <HStack gap={1} wrap="wrap">
              <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
              {workOrder.isSample && <SampleMark />}
            </HStack>
            <WorkStages status={status} />
            {workOrder.cancelReason && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{workOrder.cancelReason}</Text>}
            <MetadataList label={HALF_FOR_LABELS}>
              <MetadataListItem label={t('requests.number')}>{workOrder.number}</MetadataListItem>
              <MetadataListItem label={t('requestCategories.priority')}>{t(`priority.${workOrder.priority}`)}</MetadataListItem>
              <MetadataListItem label={t('workOrders.due')}>{dueAt ? `${dateTimeIn(timeZone, dueAt)} (${timeZone})` : '–'}</MetadataListItem>
              {estimateMinutes !== null && (
                <MetadataListItem label={t('workOrders.estimate')}>{t('maintenance.duration', { count: estimateMinutes })}</MetadataListItem>
              )}
              <MetadataListItem label={t('workOrders.responsible')}>
                {assignee ? (assignee.isActive ? assignee.name : t('workOrders.formerTechnician', { name: assignee.name })) : t('people.nobody')}
              </MetadataListItem>
              {team && <MetadataListItem label={t('approvals.team')}>{team.name}</MetadataListItem>}
              {department && <MetadataListItem label={t('departments.department')}>{department.name}</MetadataListItem>}
              <MetadataListItem label={t('requests.place')}>{placeName(workOrder.place)}</MetadataListItem>
              {asset && (
                <MetadataListItem label={t('requests.asset')}>
                  {isAllowedIn(account, 'ViewAssets', facilityId)
                    ? <Link href={assetAddress(asset.id)}>{assetEntry(t, asset).label}</Link>
                    : assetEntry(t, asset).label}
                </MetadataListItem>
              )}
              <MetadataListItem label={t('approvals.workType')}>{typeName(t, workOrder.workType)}</MetadataListItem>
              {category && <MetadataListItem label={t('requests.category')}>{category.name}</MetadataListItem>}
              <MetadataListItem label={t(workOrder.isRequest ? 'approvals.requester' : 'workOrders.enteredBy')}>
                {workOrder.isGuest ? t('approvals.guest') : workOrder.createdByName ?? '–'}
              </MetadataListItem>
              <MetadataListItem label={t('workOrders.enteredAt')}>{dateTime(workOrder.createdAt)}</MetadataListItem>
            </MetadataList>
          </SettingsGroup>
        )}
        rest={(
          <>
            <Recurrence workOrder={workOrder} />
            <WorkPdf workOrder={workOrder} />
            <ComplianceDocuments source={{ workOrderId: workOrder.id }} />
          </>
        )}
      >
        <SettingsGroup title={t('workOrders.what')}>
          <TranslatedText
            kind="Work" shown="description"
            source={{ id: workOrder.id, texts: { title: workOrder.title, description: workOrder.description } }}
          />
          {(workOrder.requesterMessage || workOrder.internalNote) && (
            <MetadataList label={HALF_FOR_LABELS}>
              {workOrder.requesterMessage && (
                <MetadataListItem label={t('workOrders.toRequester')}>
                  <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{workOrder.requesterMessage}</Text>
                </MetadataListItem>
              )}
              {workOrder.internalNote && (
                <MetadataListItem label={t('approvals.note')}>
                  <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{workOrder.internalNote}</Text>
                </MetadataListItem>
              )}
            </MetadataList>
          )}
        </SettingsGroup>
        <SupportRequests workOrder={workOrder} headingRef={supportTitle} />
        <FieldConditions workOrder={workOrder} />
        <WorkPermits workOrder={workOrder} headingRef={permitsTitle} />
        {workOrder.form && (
          <SettingsGroup title={workOrder.form.title}><FormAnswers fields={workOrder.form.fields} /></SettingsGroup>
        )}
        {workOrder.steps.length > 0 && (
          <SettingsGroup title={t('approvals.steps')}><ApprovalSteps steps={workOrder.steps} /></SettingsGroup>
        )}
        <WorkProcedure workOrder={workOrder} />
        <WorkInspection workOrder={workOrder} />
        <WorkRecording workOrderId={workOrder.id} />
        <WorkProgress workOrder={workOrder} />
        <DependentWork workOrder={workOrder} />
        <WorkMaterials workOrder={workOrder} />
        <WorkParts workOrder={workOrder} />
        <PurchaseNeeds workOrder={workOrder} />
        <WorkCosts workOrder={workOrder} />
        <WorkVendor workOrder={workOrder} />
        <WorkFindings workOrder={workOrder} />
        <WorkLastControls workOrder={workOrder} />
        <Comments workOrder={workOrder} />
        {files.length > 0 && <SettingsGroup title={t('requests.photos')}><Photos files={files} /></SettingsGroup>}
        <History id={workOrder.id} isGuest={workOrder.isGuest} />
      </DetailColumns>
    </VStack>
  );
}

/** One work order with its history. */
export default function WorkOrderPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useWorkOrder(id);
  const [open, setOpen] = useState<'assign' | 'cancel' | null>(null);
  const close = () => setOpen(null);
  return (
    <Page
      title={data?.title ?? t('workOrders.title')}
      actions={(
        <>
          {data?.canAssign && <Button label={t('workOrders.assign')} onClick={() => setOpen('assign')} />}
          <MoreActions
            items={[
              data?.canWork === true && { label: t('fieldWork.open'), href: myJobAddress(id), isButton: true },
              data?.canEdit === true && { label: t('departments.edit'), href: editWorkOrderAddress(id), isButton: true },
              data?.canCancel === true && { label: t('workOrders.cancel'), onClick: () => setOpen('cancel'), isDestructive: true },
              { label: t('workOrders.all'), href: WORK_ORDERS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <ClaimButton workOrder={data} isOffered={data.canClaim && !error} />}
      {data && <ReviewActions workOrder={data} isCurrent={!error} />}
      {data && <Details workOrder={data} />}
      {data && open === 'assign' && <AssignDialog workOrder={data} onClose={close} />}
      {data && open === 'cancel' && <CancelDialog workOrder={data} onClose={close} />}
    </Page>
  );
}
