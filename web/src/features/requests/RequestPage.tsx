import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { assetEntry, placeName, useOrgId } from '../assets/assets';
import { Upload } from '../files/Upload';
import { fileBody, IMAGE_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { TranslatedText } from '../translations/TranslatedText';
import { Photos } from './Photos';
import { REQUESTS_ADDRESS, STATUS_COLORS, useMyRequest, useRefreshRequests, type PortalRequest } from './requests';

function Details({ request }: { request: PortalRequest }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const writeSize = useFileSize();
  const refresh = useRefreshRequests();
  const path = { orgId: useOrgId(), id: request.id };
  const { status, message, decidedAt, asset, files, canChange } = request;
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/requests/mine/{id}/files', {
    params: { path, query: { name: file.name } }, ...fileBody(file),
  })).finally(refresh);
  const cancel = () => unwrap(api.POST('/api/v1/orgs/{orgId}/requests/mine/{id}/cancel', {
    params: { path }, body: { version: request.version },
  })).finally(refresh);
  return (
    <DetailColumns
      facts={(
        <SettingsGroup title={t('requests.status')}>
          <HStack><Badge variant={STATUS_COLORS[status]} label={t(`requests.${status}`)} /></HStack>
          {message && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{message}</Text>}
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('requests.number')}>{request.number}</MetadataListItem>
            <MetadataListItem label={t('requests.sentAt')}>{dateTime(request.createdAt)}</MetadataListItem>
            {decidedAt && <MetadataListItem label={t('requests.decidedAt')}>{dateTime(decidedAt)}</MetadataListItem>}
          </MetadataList>
        </SettingsGroup>
      )}
      rest={canChange && (
        <SettingsGroup title={t('requests.withdraw')} help={t('requests.withdrawHelp')}>
          <HStack><ConfirmButton label={t('requests.withdraw')} question={t('requests.withdrawQuestion')} onConfirm={cancel} /></HStack>
        </SettingsGroup>
      )}
    >
      <SettingsGroup title={t('requests.what')}>
        <TranslatedText
          kind="Work" shown="description" source={{ id: request.id, texts: { title: request.title, description: request.description } }}
        />
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('requests.category')}>{request.categoryName}</MetadataListItem>
          <MetadataListItem label={t('requests.place')}>{placeName(request.place)}</MetadataListItem>
          {asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, asset).label}</MetadataListItem>}
        </MetadataList>
      </SettingsGroup>
      {request.form && (
        <SettingsGroup title={request.form.title}><FormAnswers fields={request.form.fields} /></SettingsGroup>
      )}
      <SettingsGroup title={t('requests.photos')}>
        {files.length > 0 ? <Photos files={files} /> : <Text color="secondary">{t('requests.noPhotos')}</Text>}
        {canChange && (
          <Upload label={t('requests.choosePhoto')} help={t('requests.photoHelp', { size: writeSize(MAX_FILE_SIZE) })} accept={IMAGE_TYPES} send={send} />
        )}
      </SettingsGroup>
    </DetailColumns>
  );
}

/** One request, as the person who sent it may see it. */
export default function RequestPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useMyRequest(id);
  return (
    <Page title={data?.title ?? t('requests.title')} actions={<Link href={REQUESTS_ADDRESS}>{t('requests.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details request={data} />}
    </Page>
  );
}
