import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { JOB_COLORS } from '../vendors/vendors';
import { StepDialog, type Step } from './StepDialog';
import { isGone, PORTAL_ADDRESS, portalFileAddress, usePortalChanges, usePortalJob, type PortalFile, type PortalJob } from './portal';

function FileName({ jobId, file: { id, name, scanState } }: { jobId: string; file: PortalFile }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  return scanState === 'Clean' ? <Link href={portalFileAddress(orgId, jobId, id)}>{name}</Link> : (
    <VStack>
      <Text>{name}</Text>
      <Text type="supporting" color="secondary">{t(`files.state.${scanState}`)}</Text>
    </VStack>
  );
}

function Job({ job }: { job: PortalJob }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const navigate = useNavigate();
  const writeSize = useFileSize();
  const { report, upload } = usePortalChanges(job.id);
  const { status, version, updates, files } = job;
  const [open, setOpen] = useState<Step | null>(null);
  const accepting = useMutation({ mutationFn: () => report({ step: 'Accept', text: null, plannedArrivalAt: null, version }) });
  const isWorking = status === 'Accepted' || status === 'InProgress';
  useFocusAfter(open !== null);
  useFocusAfter(status === 'Offered');
  return (
    <VStack gap={6}>
      <SettingsGroup title={t('vendorJobs.instructions')}>
        <HStack><Badge variant={JOB_COLORS[status]} label={t(`vendorJobs.statuses.${status}`)} /></HStack>
        {job.returnReason && isWorking && <Banner status="warning" container="card" title={t('portal.returned')} description={job.returnReason} />}
        <Text>{job.instructions}</Text>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('requests.number')}>{job.number}</MetadataListItem>
          <MetadataListItem label={t('requests.place')}>{job.place.join(' › ')}</MetadataListItem>
          {job.assetName && <MetadataListItem label={t('requests.asset')}>{job.assetName}</MetadataListItem>}
          <MetadataListItem label={t('vendorJobs.dispatchedAt')}>{dateTime(job.dispatchedAt)}</MetadataListItem>
          {job.responseDueAt && <MetadataListItem label={t('vendorJobs.responseDue')}>{dateTime(job.responseDueAt)}</MetadataListItem>}
          {job.serviceDueAt && <MetadataListItem label={t('vendorJobs.serviceDue')}>{dateTime(job.serviceDueAt)}</MetadataListItem>}
          {job.plannedArrivalAt && <MetadataListItem label={t('vendorJobs.plannedArrival')}>{dateTime(job.plannedArrivalAt)}</MetadataListItem>}
          {job.submittedAt && <MetadataListItem label={t('portal.submittedAt')}>{dateTime(job.submittedAt)}</MetadataListItem>}
        </MetadataList>
        <ProblemBanner error={accepting.error} />
        <Unconfirmed error={accepting.error} />
        {status === 'Submitted' && <Text>{t('portal.waiting')}</Text>}
        <HStack gap={2} wrap="wrap">
          {status === 'Offered' && (
            <Button label={t('portal.steps.Accept')} variant="primary" isLoading={accepting.isPending} onClick={() => accepting.mutate()} />
          )}
          {isWorking && (
            <>
              <Button label={t('portal.steps.PlanArrival')} onClick={() => setOpen('PlanArrival')} />
              <Button label={t('portal.steps.ReportProgress')} onClick={() => setOpen('ReportProgress')} />
              <Button label={t('portal.steps.Submit')} variant="primary" onClick={() => setOpen('Submit')} />
            </>
          )}
          {(status === 'Offered' || status === 'Accepted') && (
            <Button label={t('portal.steps.Decline')} variant="ghost" onClick={() => setOpen('Decline')} />
          )}
        </HStack>
      </SettingsGroup>
      <SettingsGroup title={t('vendorJobs.files')}>
        {files.length === 0 && <Text color="secondary">{t('files.none')}</Text>}
        {files.length > 0 && (
          <List hasDividers aria-label={t('vendorJobs.files')}>
            {files.map((file) => (
              <ListItem
                key={file.id}
                label={<FileName jobId={job.id} file={file} />}
                description={<Text type="supporting">{`${t(file.isOwn ? 'portal.ownFile' : 'portal.sharedFile')} · ${dateTime(file.addedAt)}`}</Text>}
              />
            ))}
          </List>
        )}
        {isWorking && (
          <Upload
            label={t('portal.proof')}
            help={t('files.help', { size: writeSize(MAX_FILE_SIZE) })}
            accept={DOCUMENT_TYPES}
            send={upload}
          />
        )}
      </SettingsGroup>
      {updates.length > 0 && (
        <SettingsGroup title={t('vendorJobs.updates')}>
          <List hasDividers aria-label={t('vendorJobs.updates')}>
            {updates.map(({ id, kind, text, plannedArrivalAt, recordedAt }) => (
              <ListItem
                key={id}
                label={t(`vendorJobs.kinds.${kind}`)}
                description={(
                  <VStack gap={0}>
                    {text && <Text>{text}</Text>}
                    {plannedArrivalAt && <Text>{dateTime(plannedArrivalAt)}</Text>}
                    <Text color="secondary">{dateTime(recordedAt)}</Text>
                  </VStack>
                )}
              />
            ))}
          </List>
        </SettingsGroup>
      )}
      {open !== null && (
        <StepDialog
          step={open}
          job={job}
          // A job that was given back is no longer there to be shown.
          onDone={() => (open === 'Decline' ? void navigate(PORTAL_ADDRESS, { replace: true }) : setOpen(null))}
          onClose={() => setOpen(null)}
        />
      )}
    </VStack>
  );
}

/** One job of an outside person. When it is cancelled or the access ends, the page says only that. */
export default function PortalJobPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = usePortalJob(id);
  const gone = isGone(error);
  const job = gone ? undefined : data;
  return (
    <Page title={job?.title ?? t('portal.job')} actions={<Link href={PORTAL_ADDRESS}>{t('portal.all')}</Link>}>
      <ProblemBanner error={gone ? null : error} />
      {gone && <EmptyState title={t('portal.gone')} description={t('portal.goneHelp')} headingLevel={2} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {job && <Job job={job} />}
    </Page>
  );
}
