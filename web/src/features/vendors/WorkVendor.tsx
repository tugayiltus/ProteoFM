import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { FileLink } from '../files/FileLink';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { DispatchDialog } from './DispatchDialog';
import { JobTextDialog, RatingDialog, ShareDialog, type JobText } from './JobDialogs';
import { JOB_COLORS, isOpenJob, useVendorChanges, useWorkVendorJobs, type VendorJobItem } from './vendors';

const CLOSED_WORK = new Set(['Closed', 'Cancelled', 'Rejected', 'PendingApproval']);

function Job({ job, workOrder, canManage }: { job: VendorJobItem; workOrder: WorkOrderDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  const { complete, hideFile } = useVendorChanges();
  const [open, setOpen] = useState<JobText | 'share' | 'rate' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const { status, version, updates, files, rating } = job;
  const isOpen = isOpenJob(job);
  const time = (instant: string | null) => (instant ? dateTimeIn(workOrder.timeZone, instant) : '–');
  const shared = new Set(files.map(({ fileId }) => fileId));
  const left = workOrder.files.filter(({ id }) => !shared.has(id));
  return (
    <VStack gap={3}>
      <HStack gap={2} wrap="wrap">
        <Text weight="bold">{job.vendor.name}</Text>
        <Badge variant={JOB_COLORS[status]} label={t(`vendorJobs.statuses.${status}`)} />
      </HStack>
      <Text>{job.instructions}</Text>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('vendorJobs.dispatchedAt')}>{time(job.dispatchedAt)}</MetadataListItem>
        <MetadataListItem label={t('vendorJobs.responseDue')}>{time(job.responseDueAt)}</MetadataListItem>
        <MetadataListItem label={t('vendorJobs.serviceDue')}>{time(job.serviceDueAt)}</MetadataListItem>
        {job.plannedArrivalAt && <MetadataListItem label={t('vendorJobs.plannedArrival')}>{time(job.plannedArrivalAt)}</MetadataListItem>}
        {job.returnReason && <MetadataListItem label={t('vendorJobs.returnReason')}>{job.returnReason}</MetadataListItem>}
        {job.closeReason && <MetadataListItem label={t('vendorJobs.closeReason')}>{job.closeReason}</MetadataListItem>}
        {job.internalNote && <MetadataListItem label={t('approvals.note')}>{job.internalNote}</MetadataListItem>}
        {rating && (
          <MetadataListItem label={t('vendors.rating')}>
            {[`${rating.score} / 5`, rating.comment, rating.ratedByName].filter(Boolean).join(' · ')}
          </MetadataListItem>
        )}
      </MetadataList>
      {updates.length > 0 && (
        <List hasDividers aria-label={t('vendorJobs.updates')}>
          {updates.map((update) => (
            <ListItem
              key={update.id}
              label={t(`vendorJobs.kinds.${update.kind}`)}
              description={(
                <VStack gap={0}>
                  {update.text && <Text>{update.text}</Text>}
                  {update.plannedArrivalAt && <Text>{time(update.plannedArrivalAt)}</Text>}
                  <Text color="secondary">
                    {[update.recordedByName, t(`vendorJobs.sources.${update.source}`), dateTime(update.recordedAt)].filter(Boolean).join(' · ')}
                  </Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {files.length > 0 && (
        <List hasDividers aria-label={t('vendorJobs.files')}>
          {files.map(({ fileId, name, source }) => (
            <ListItem
              key={fileId}
              label={<FileLink file={{ id: fileId, name, scanState: workOrder.files.find(({ id }) => id === fileId)?.scanState ?? 'Clean' }} />}
              description={(
                <VStack gap={1}>
                  <Text color="secondary">{t(`vendorJobs.fileSources.${source}`)}</Text>
                  {canManage && isOpen && source === 'Organization' && (
                    <HStack>
                      <ConfirmButton
                        label={t('vendorJobs.hideOne', { name })}
                        question={t('vendorJobs.hideHelp')}
                        onConfirm={() => hideFile(job.id, fileId)}
                      />
                    </HStack>
                  )}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {canManage && (
        <HStack gap={2} wrap="wrap">
          {status === 'Submitted' && (
            <>
              <ConfirmButton
                label={t('vendorJobs.approve')}
                question={t('vendorJobs.approveHelp')}
                onConfirm={() => complete(job.id, { version })}
                isRepeatable
              />
              <Button label={t('vendorJobs.sendBack')} onClick={() => setOpen('sendBack')} />
            </>
          )}
          {isOpen && left.length > 0 && <Button label={t('vendorJobs.share')} onClick={() => setOpen('share')} />}
          {isOpen && <Button label={t('vendorJobs.serviceNote')} onClick={() => setOpen('serviceNote')} />}
          {isOpen && <Button label={t('vendorJobs.note')} onClick={() => setOpen('note')} />}
          {isOpen && <Button label={t('vendorJobs.cancel')} onClick={() => setOpen('cancel')} />}
          {status === 'Completed' && !rating && <Button label={t('vendorJobs.rate')} onClick={() => setOpen('rate')} />}
        </HStack>
      )}
      {open === 'share' && <ShareDialog job={job} files={left} onClose={close} />}
      {open === 'rate' && <RatingDialog job={job} onClose={close} />}
      {open !== null && open !== 'share' && open !== 'rate' && <JobTextDialog what={open} job={job} onClose={close} />}
    </VStack>
  );
}

/** The outside service of a work: who has it, what came back, and what the vendor may see. */
export function WorkVendor({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useWorkVendorJobs(workOrder.id);
  const [isDispatching, setDispatching] = useState(false);
  useFocusAfter(isDispatching);
  const canManage = isAllowedIn(account, 'ManageWorkOrders', workOrder.facilityId);
  const canDispatch = canManage && isAllowedSomewhere(account, 'ViewVendors') && !CLOSED_WORK.has(workOrder.status)
    && data !== undefined && !data.some(isOpenJob);
  if (!error && !canManage && !data?.length) {
    return null;
  }

  return (
    <SettingsGroup title={t('vendorJobs.title')} help={t('vendorJobs.help')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('vendorJobs.none')}</Text>}
      {data?.map((job) => <Job key={job.id} job={job} workOrder={workOrder} canManage={canManage} />)}
      {canDispatch && <HStack><Button label={t('vendorJobs.dispatch')} onClick={() => setDispatching(true)} /></HStack>}
      {isDispatching && <DispatchDialog workOrder={workOrder} onClose={() => setDispatching(false)} />}
    </SettingsGroup>
  );
}
