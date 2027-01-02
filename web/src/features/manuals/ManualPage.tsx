import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { DetailColumns } from '../../shell/DetailColumns';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { fileBody, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { canWriteProcedures } from '../procedures/procedures';
import { ManualDialog } from './ManualDialog';
import { ManualProcedures } from './ManualProcedures';
import { WithdrawDialog } from './WithdrawDialog';
import { ManualBadge, ManualTable, Section } from './labels';
import { MANUALS_ADDRESS, manualAddress, useManual, useManuals, useRefreshManuals, type ManualItem } from './manuals';

const PDF = 'application/pdf';

/** The file of an edition with the state of its check. An edition takes one file and keeps it. */
function ManualFile({ manual: { id, file, withdrawnAt }, canWrite }: { manual: ManualItem; canWrite: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const writeSize = useFileSize();
  const refresh = useRefreshManuals();
  const send = async (chosen: File) => {
    try {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/manuals/{id}/files', {
        params: { path: { orgId, id }, query: { name: chosen.name } }, ...fileBody(chosen),
      }));
    } finally {
      // After a lost answer the file can have arrived. An edition takes only one, so the page has to know.
      await refresh();
    }
  };
  return (
    <SettingsGroup title={t('manuals.file')} help={t('manuals.fileHelp')}>
      {file ? <FileLink file={file} /> : <Text>{t('files.none')}</Text>}
      {canWrite && (
        <Upload
          label={t('manuals.choosePdf')}
          help={t('manuals.pdfHelp', { size: writeSize(MAX_FILE_SIZE) })}
          accept={PDF}
          wrongType={t('manuals.onlyPdf')}
          send={send}
          isOffered={file === null && withdrawnAt === null}
        />
      )}
    </SettingsGroup>
  );
}

function Editions({ seriesId }: { seriesId: string }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, error } = useManuals({ seriesId, page });
  return (
    <Section title={t('manuals.editions')} help={t('manuals.editionsHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <ManualTable label={t('manuals.editions')} items={data.items} />}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('manuals.editions') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </Section>
  );
}

function Details({ manual }: { manual: ManualItem }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const { manufacturer, model, edition, startsOn, endsOn, pageCount, replacedById, withdrawnAt, withdrawalReason } = manual;
  return (
    <>
      {withdrawnAt !== null && (
        <Banner
          status="warning"
          container="card"
          title={t('manuals.withdrawnAt', { time: dateTime(withdrawnAt) })}
          description={t('approvals.stepReason', { reason: withdrawalReason ?? '–' })}
        />
      )}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.state')}><ManualBadge manual={manual} /></MetadataListItem>
        <MetadataListItem label={t('assets.brand')}>{manufacturer}</MetadataListItem>
        <MetadataListItem label={t('assets.model')}>{model}</MetadataListItem>
        <MetadataListItem label={t('manuals.edition')}>{edition}</MetadataListItem>
        <MetadataListItem label={t('manuals.startsOn')}>{day(startsOn)}</MetadataListItem>
        <MetadataListItem label={t('manuals.endsOn')}>{endsOn ? day(endsOn) : '–'}</MetadataListItem>
        <MetadataListItem label={t('manuals.pageCount')}>{pageCount ?? '–'}</MetadataListItem>
        {replacedById !== null && (
          <MetadataListItem label={t('manuals.replacedBy')}>
            <Link href={manualAddress(replacedById)}>{t('manuals.openNext')}</Link>
          </MetadataListItem>
        )}
      </MetadataList>
    </>
  );
}

function Manual({ id }: { id: string }) {
  const { t } = useTranslation();
  const canWrite = canWriteProcedures(useSignedIn());
  const { data, error } = useManual(id);
  const [open, setOpen] = useState<'next' | 'withdraw' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  return (
    <Page
      title={data?.title ?? t('manuals.one')}
      actions={(
        <>
          {canWrite && data?.replacedById === null && (
            <Button label={t('manuals.next')} variant="primary" onClick={() => setOpen('next')} />
          )}
          <MoreActions
            items={[
              canWrite && data?.withdrawnAt === null && { label: t('manuals.withdraw'), onClick: () => setOpen('withdraw') },
              { label: t('manuals.all'), href: MANUALS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <DetailColumns facts={<Details manual={data} />}>
            <ManualFile manual={data} canWrite={canWrite} />
            <Editions seriesId={data.seriesId} />
            {canWrite && <ManualProcedures manualId={id} />}
          </DetailColumns>
          {open === 'next' && <ManualDialog before={data} onClose={close} />}
          {open === 'withdraw' && <WithdrawDialog manual={data} onClose={close} />}
        </>
      )}
    </Page>
  );
}

/** One edition of a manual: whether it is in force, its file, its other editions and the procedures with steps from it. */
export default function ManualPage() {
  const { id = '' } = useParams();
  // Another edition is another record: nothing that was open for the last one may stay.
  return <Manual key={id} id={id} />;
}
