import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, fileBody, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { CertificateDialog } from './CertificateDialog';
import { useCertificate, useRefreshChecks, viewAddress, type CertificateVersionItem } from './controls';
import { AssetLink, CertificateBadge, Notice } from './labels';

function Version({ certificateId, version, canManage }: { certificateId: string; version: CertificateVersionItem; canManage: boolean }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const writeSize = useFileSize();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const { id, number, documentNumber, issuer, validFrom, validUntil, state, file, createdBy, createdAt } = version;
  const send = async (chosen: File) => {
    try {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/certificates/{id}/versions/{versionId}/files', {
        params: { path: { orgId, id: certificateId, versionId: id }, query: { name: chosen.name } }, ...fileBody(chosen),
      }));
    } finally {
      // After a lost answer the file can have arrived. A version takes only one, so the page has to know.
      await refresh();
    }
  };
  return (
    <SettingsGroup title={t('checks.versionNumber', { number })}>
      <HStack><CertificateBadge state={state} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('checks.documentNumber')}>{documentNumber}</MetadataListItem>
        <MetadataListItem label={t('checks.issuer')}>{issuer}</MetadataListItem>
        <MetadataListItem label={t('checks.validFrom')}>{day(validFrom)}</MetadataListItem>
        <MetadataListItem label={t('checks.validUntil')}>{day(validUntil)}</MetadataListItem>
        <MetadataListItem label={t('files.name')}>{file ? <FileLink file={file} /> : t('files.none')}</MetadataListItem>
        <MetadataListItem label={t('workOrders.enteredBy')}>{createdBy ?? t('workPage.formerMember')}</MetadataListItem>
        <MetadataListItem label={t('workOrders.enteredAt')}>{dateTime(createdAt)}</MetadataListItem>
      </MetadataList>
      {canManage && (
        <Upload
          label={t('checks.fileOf', { number })}
          help={`${t('files.help', { size: writeSize(MAX_FILE_SIZE) })} ${t('checks.fileOnce')}`}
          accept={DOCUMENT_TYPES}
          send={send}
          isOffered={file === null}
        />
      )}
    </SettingsGroup>
  );
}

/** One certificate with every version. An earlier version stays when a later one follows. */
export default function CertificatePage() {
  const { t } = useTranslation();
  const { day } = useDates();
  const account = useSignedIn();
  const { id = '' } = useParams();
  const { data, error } = useCertificate(id);
  const [isRenewed, setIsRenewed] = useState(false);
  const canManage = data !== undefined && isAllowedIn(account, 'ManageAssets', data.facilityId);
  useFocusAfter(isRenewed);
  return (
    <Page
      title={data?.name ?? t('checks.certificate')}
      actions={(
        <>
          {canManage && <Button label={t('checks.renew')} variant="primary" onClick={() => setIsRenewed(true)} />}
          <Link href={viewAddress('certificates')}>{t('checks.allCertificates')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <Notice />
          <DetailColumns
            facts={(
              <MetadataList label={HALF_FOR_LABELS}>
                <MetadataListItem label={t('requests.status')}><CertificateBadge state={data.state} /></MetadataListItem>
                <MetadataListItem label={t('requests.asset')}><AssetLink asset={data.asset} /></MetadataListItem>
                <MetadataListItem label={t('checks.validUntil')}>{day(data.validUntil)}</MetadataListItem>
              </MetadataList>
            )}
          >
            {data.versions.map((version) => <Version key={version.id} certificateId={id} version={version} canManage={canManage} />)}
          </DetailColumns>
          {isRenewed && <CertificateDialog certificate={data} onClose={() => setIsRenewed(false)} />}
        </>
      )}
    </Page>
  );
}
