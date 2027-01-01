import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { FileLink } from './FileLink';
import { Upload } from './Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, thumbnailAddress, useFileSize } from './files';

type FileItem = components['schemas']['FileItem'];

const PREVIEW_SIZE = 48;
const NAME_WIDTH = 220;
const CELL_WIDTH = 140;

function Name({ file }: { file: FileItem }) {
  const orgId = useOrgId();
  return (
    <HStack gap={3} vAlign="center">
      {file.hasThumbnail && file.scanState === 'Clean' && (
        <img
          src={thumbnailAddress(orgId, file.id)}
          alt=""
          width={PREVIEW_SIZE}
          height={PREVIEW_SIZE}
          loading="lazy"
          style={{ objectFit: 'cover' }}
        />
      )}
      <FileLink file={file} />
    </HStack>
  );
}

function Delete({ file: { id, name }, refresh }: { file: FileItem; refresh: () => Promise<void> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const remove = () => unwrap(api.DELETE('/api/v1/orgs/{orgId}/files/{id}', { params: { path: { orgId, id } } })).finally(refresh);
  return <ConfirmButton label={t('files.delete', { name })} question={t('files.question')} onConfirm={remove}>{t('rowActions.delete')}</ConfirmButton>;
}

interface Props {
  label: string;
  data: { items: FileItem[]; total: number } | undefined;
  error: Error | null;
  /** Whether the person may add and delete files. */
  canManage: boolean;
  send: (file: File) => Promise<unknown>;
  /** Reads the list again after a change. */
  refresh: () => Promise<void>;
}

/** The photos and documents of one record. The page of the list stands in the address. */
export function FileList({ label, data, error, canManage, send, refresh }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const writeSize = useFileSize();
  const { page, change } = useAddressFilter();
  return (
    <VStack gap={4}>
      {canManage && (
        <Upload label={t('files.choose')} help={t('files.help', { size: writeSize(MAX_FILE_SIZE) })} accept={DOCUMENT_TYPES} send={(file) => send(file).finally(refresh)} />
      )}
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={t('files.none')} />}
      {data && data.items.length > 0 && (
        <RecordTable<FileItem & Record<string, unknown>>
          aria-label={label}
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
              renderCell: (file: FileItem) => <Delete file={file} refresh={refresh} />,
            }] : []),
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: label })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
