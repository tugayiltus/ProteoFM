import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { fromData } from '../evidence/markData';
import { useMarkTexts } from '../evidence/useMarkTexts';
import { FileLink } from '../files/FileLink';
import { thumbnailAddress } from '../files/files';
import { isPhoto, type Evidence } from './inspections';

const PREVIEW_SIZE = 96;

/** A file of a question: what it is, who added it and when. The link opens the file itself. */
export function EvidenceFile({ piece: { file, originalId, marks, createdByName, createdAt }, zone }: { piece: Evidence; zone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const orgId = useOrgId();
  const { nameOf, describe } = useMarkTexts();
  return (
    <VStack gap={1}>
      {file && isPhoto(file) && file.scanState === 'Clean' && (
        <img
          src={thumbnailAddress(orgId, file.id)}
          alt=""
          width={PREVIEW_SIZE}
          height={PREVIEW_SIZE}
          loading="lazy"
          style={{ objectFit: 'cover' }}
        />
      )}
      {file && <FileLink file={file} />}
      {originalId && <Text type="supporting" color="secondary">{t('inspections.evidence.withMarks')}</Text>}
      {marks.length > 0 && (
        <List aria-label={t('evidence.marks')} density="compact">
          {fromData(marks).map((mark, index) => <ListItem key={mark.id} label={nameOf(mark, index)} description={<Text type="supporting">{describe(mark)}</Text>} />)}
        </List>
      )}
      <Text type="supporting" color="secondary">
        {t('inspections.evidence.added', { name: createdByName ?? '–', time: dateTimeIn(zone, createdAt) })}
      </Text>
    </VStack>
  );
}
