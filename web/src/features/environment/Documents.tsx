import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { useObligationSteps, type DocumentItem, type ObligationDetails } from './environment';

interface DocumentProps { obligationId: string; document: DocumentItem; canChange: boolean; onRenew: () => void }

function Document({ obligationId, document, canChange, onRenew }: DocumentProps) {
  const { t } = useTranslation();
  const writeSize = useFileSize();
  const { addFile } = useObligationSteps(obligationId);
  const { day, dateTime } = useDates();
  const { id, name, documentNumber, validUntil, hasEnded, renewsId, renewedById, file, createdBy, createdAt } = document;
  return (
    <VStack gap={1}>
      {(hasEnded || renewedById) && (
        <HStack gap={2} wrap="wrap">
          {hasEnded && <Badge variant={renewedById ? 'neutral' : 'error'} label={t('environment.hasEnded')} />}
          {renewedById && <Badge variant="success" label={t('environment.renewed')} />}
        </HStack>
      )}
      {documentNumber && <Text>{`${t('checks.documentNumber')}: ${documentNumber}`}</Text>}
      <Text>{validUntil ? `${t('checks.validUntil')}: ${day(validUntil)}` : t('environment.noEnd')}</Text>
      {renewsId && <Text>{t('environment.renews')}</Text>}
      <HStack gap={1} wrap="wrap"><Text>{`${t('files.name')}:`}</Text>{file ? <FileLink file={file} /> : <Text>{t('files.none')}</Text>}</HStack>
      <Text type="supporting">{`${t('workOrders.enteredBy')}: ${createdBy ?? t('workPage.formerMember')}, ${dateTime(createdAt)}`}</Text>
      {canChange && (
        <Upload
          label={t('environment.fileOf', { name })}
          help={`${t('files.help', { size: writeSize(MAX_FILE_SIZE) })} ${t('environment.fileOnce')}`}
          accept={DOCUMENT_TYPES}
          send={(chosen) => addFile(id, chosen)}
          isOffered={file === null}
        />
      )}
      {canChange && !renewedById && <HStack><Button label={t('environment.renewDocument', { name })} onClick={onRenew} /></HStack>}
    </VStack>
  );
}

interface Props { obligation: ObligationDetails; onAdd: () => void; onRenew: (document: DocumentItem) => void }

/** The papers of an obligation. One that was renewed stays. */
export function Documents({ obligation: { item, documents, canChange }, onAdd, onRenew }: Props) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('environment.documents')} help={t('environment.documentsHelp')}>
      {documents.length === 0 && <Text>{t('environment.noDocuments')}</Text>}
      {documents.length > 0 && (
        <List aria-label={t('environment.documents')} hasDividers>
          {documents.map((one) => (
            <ListItem
              key={one.id}
              label={one.name}
              description={<Document obligationId={item.id} document={one} canChange={canChange} onRenew={() => onRenew(one)} />}
            />
          ))}
        </List>
      )}
      {canChange && <HStack><Button label={t('environment.newDocument')} onClick={onAdd} /></HStack>}
    </SettingsGroup>
  );
}
