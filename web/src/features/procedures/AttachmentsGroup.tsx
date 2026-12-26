import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { MAX_FILE_SIZE, thumbnailAddress, useFileSize } from '../files/files';
import type { Definition } from './definition';
import { MAX_FILES, PROCEDURE_FILE_TYPES, useProcedureFileChanges, usersOf, type FileItem } from './procedureFiles';

const PREVIEW_SIZE = 48;

interface Props {
  id: string;
  files: FileItem[] | undefined;
  error: Error | null;
  /** The draft in the editor. A file that it shows is not offered for deletion. */
  definition: Definition;
  /** An archived procedure keeps its files as they are. */
  canChange: boolean;
}

/** The files that the steps of a procedure can show. */
export function AttachmentsGroup({ id, files, error, definition, canChange }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const writeSize = useFileSize();
  const orgId = useOrgId();
  const { upload, remove } = useProcedureFileChanges(id);
  const isFull = files !== undefined && files.length >= MAX_FILES;
  return (
    <SettingsGroup title={t('procedures.attachments.title')} help={t('procedures.attachments.help')}>
      <ProblemBanner error={error} />
      {!files && !error && <Spinner label={t('common.loading')} />}
      {files && <Text type="supporting" color="secondary">{t('procedures.attachments.room', { number: files.length, most: MAX_FILES })}</Text>}
      {files && files.length > 0 && (
        <List hasDividers aria-label={t('procedures.attachments.title')}>
          {files.map((file) => {
            const users = usersOf(definition, file.id);
            return (
              <ListItem
                key={file.id}
                startContent={file.hasThumbnail && file.scanState === 'Clean' && (
                  <img
                    src={thumbnailAddress(orgId, file.id)}
                    alt=""
                    width={PREVIEW_SIZE}
                    height={PREVIEW_SIZE}
                    loading="lazy"
                    style={{ objectFit: 'cover' }}
                  />
                )}
                label={<FileLink file={file} />}
                description={(
                  <VStack gap={1}>
                    <Text color="secondary">{`${file.createdByName ?? '–'} · ${dateTime(file.createdAt)} · ${writeSize(file.size)}`}</Text>
                    {users.length > 0 && (
                      <Text color="secondary">
                        {t('procedures.attachments.usedIn', { names: users.map(({ label }) => label.trim() || t('procedures.unnamedField')).join(', ') })}
                      </Text>
                    )}
                    {canChange && users.length === 0 && (
                      <ConfirmButton label={t('files.delete', { name: file.name })} question={t('files.question')} onConfirm={() => remove(file.id)} />
                    )}
                  </VStack>
                )}
              />
            );
          })}
        </List>
      )}
      {canChange && isFull && <Text>{t('procedures.attachments.full')}</Text>}
      <Upload
        label={t('procedures.attachments.choose')}
        help={t('procedures.attachments.uploadHelp', { size: writeSize(MAX_FILE_SIZE) })}
        accept={PROCEDURE_FILE_TYPES}
        wrongType={t('procedures.attachments.wrongType')}
        send={upload}
        isRepeatable
        isOffered={canChange && files !== undefined && !isFull}
      />
    </SettingsGroup>
  );
}
