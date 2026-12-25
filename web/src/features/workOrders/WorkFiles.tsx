import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { Upload } from '../files/Upload';
import { contentAddress, DOCUMENT_TYPES, MAX_FILE_SIZE, thumbnailAddress, useFileSize } from '../files/files';
import { canAddFile, useSendFile, useWorkFiles } from './fulfilment';
import type { WorkOrderDetails } from './workOrders';

const PREVIEW_SIZE = 48;

/** The photos and documents that show how the work was done. */
export function WorkFiles({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const writeSize = useFileSize();
  const orgId = useOrgId();
  const { data, error } = useWorkFiles(workOrder.id);
  const send = useSendFile(workOrder.id);
  return (
    <SettingsGroup title={t('fieldWork.files')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('files.none')}</Text>}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('fieldWork.files')}>
          {data.map(({ id, name, size, hasThumbnail, createdByName, createdAt }) => (
            <ListItem
              key={id}
              startContent={hasThumbnail && (
                <img
                  src={thumbnailAddress(orgId, id)}
                  alt=""
                  width={PREVIEW_SIZE}
                  height={PREVIEW_SIZE}
                  loading="lazy"
                  style={{ objectFit: 'cover' }}
                />
              )}
              label={<Link href={contentAddress(orgId, id)}>{name}</Link>}
              description={(
                <VStack>
                  <Text color="secondary">{`${createdByName ?? '–'} · ${dateTime(createdAt)}`}</Text>
                  <Text color="secondary">{writeSize(size)}</Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {canAddFile(workOrder) && (
        <Upload
          label={t('files.choose')}
          help={t('files.help', { size: writeSize(MAX_FILE_SIZE) })}
          accept={DOCUMENT_TYPES}
          send={send}
          isRepeatable
        />
      )}
    </SettingsGroup>
  );
}
