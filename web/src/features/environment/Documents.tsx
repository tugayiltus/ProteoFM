import { Badge } from '@astryxdesign/core/Badge';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { FileLink } from '../files/FileLink';
import type { DocumentItem, ObligationDetails } from './environment';

function Document({ document }: { document: DocumentItem }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const { documentNumber, validUntil, hasEnded, renewsId, renewedById, file, createdBy, createdAt } = document;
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
    </VStack>
  );
}

/** The papers of an obligation. One that was renewed stays. */
export function Documents({ obligation: { documents } }: { obligation: ObligationDetails }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('environment.documents')} help={t('environment.documentsHelp')}>
      {documents.length === 0 && <Text>{t('environment.noDocuments')}</Text>}
      {documents.length > 0 && (
        <List aria-label={t('environment.documents')} hasDividers>
          {documents.map((one) => <ListItem key={one.id} label={one.name} description={<Document document={one} />} />)}
        </List>
      )}
    </SettingsGroup>
  );
}
