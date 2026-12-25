import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { Upload } from '../files/Upload';
import { contentAddress, DOCUMENT_TYPES, fileBody, MAX_FILE_SIZE, thumbnailAddress, useFileSize } from '../files/files';
import { useAssetFiles, useOrgId, useRefreshAssets } from './assets';

type FileItem = components['schemas']['FileItem'];

const PREVIEW_SIZE = 48;
const NAME_WIDTH = 220;
const CELL_WIDTH = 140;

function Name({ file: { id, name, hasThumbnail } }: { file: FileItem }) {
  const orgId = useOrgId();
  return (
    <HStack gap={3} vAlign="center">
      {hasThumbnail && (
        <img
          src={thumbnailAddress(orgId, id)}
          alt=""
          width={PREVIEW_SIZE}
          height={PREVIEW_SIZE}
          loading="lazy"
          style={{ objectFit: 'cover' }}
        />
      )}
      <Link href={contentAddress(orgId, id)}>{name}</Link>
    </HStack>
  );
}

function Delete({ file: { id, name } }: { file: FileItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  const remove = () => unwrap(api.DELETE('/api/v1/orgs/{orgId}/files/{id}', { params: { path: { orgId, id } } })).finally(refresh);
  return <ConfirmButton label={t('files.delete', { name })} question={t('files.question')} onConfirm={remove} />;
}

/** The photos and documents of an asset. */
export function AssetFiles({ id, canManage }: { id: string; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const writeSize = useFileSize();
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  const { page, change } = useAddressFilter();
  const { data, error } = useAssetFiles(id, page);
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/files', {
    params: { path: { orgId, id }, query: { name: file.name } }, ...fileBody(file),
  })).finally(refresh);
  return (
    <VStack gap={4}>
      {canManage && (
        <Upload label={t('files.choose')} help={t('files.help', { size: writeSize(MAX_FILE_SIZE) })} accept={DOCUMENT_TYPES} send={send} />
      )}
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={t('files.none')} />}
      {data && data.items.length > 0 && (
        <Table<FileItem & Record<string, unknown>>
          aria-label={t('assets.files')}
          idKey="id"
          data={data.items}
          columns={[
            { key: 'name', header: t('files.name'), width: proportional(2, { minWidth: NAME_WIDTH }), renderCell: (file) => <Name file={file} /> },
            {
              key: 'size', header: t('files.size'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ size }) => <Text>{writeSize(size)}</Text>,
            },
            {
              key: 'createdByName', header: t('files.by'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdByName }) => <Text>{createdByName ?? '–'}</Text>,
            },
            {
              key: 'createdAt', header: t('assets.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
            ...(canManage ? [{
              key: 'delete', header: t('common.remove'), width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: (file: FileItem) => <Delete file={file} />,
            }] : []),
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
