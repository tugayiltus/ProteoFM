import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { allFields, type Field } from '../procedures/definition';
import { readLabel, type ReadPart } from '../procedures/readPart';
import { ResultBadge } from './ResultBadge';
import type { InspectionDetails, QuestionForm } from './inspections';
import { goToQuestion } from './questionId';

function Items({ title, fields, read }: { title: string; fields: Field[]; read: ReadPart }) {
  return fields.length > 0 && (
    <VStack gap={1}>
      <Text type="label">{title}</Text>
      <List aria-label={title}>
        {fields.map((field) => {
          const { text, lang } = readLabel(field, read);
          return <ListItem key={field.id} label={<span lang={lang}>{text}</span>} onClick={() => goToQuestion(field.id)} />;
        })}
      </List>
    </VStack>
  );
}

/** How an inspection ended: its score, what failed, and what of it was critical. */
export function Result({ inspection: { result }, form, read }: { inspection: InspectionDetails; form: QuestionForm; read: ReadPart }) {
  const { t } = useTranslation();
  const fields = allFields(form.definition);
  const failed = fields.filter(({ id }) => result.failedFieldIds.includes(id));
  const critical = fields.filter(({ id }) => result.criticalFieldIds.includes(id));
  return (
    <SettingsGroup title={t('inspections.result')}>
      <ResultBadge isNonconforming={result.isNonconforming} score={result.score} />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('inspections.points')}>
          {result.score === null ? t('inspections.noScore') : t('inspections.pointsOf', { points: result.points, highest: result.highestPoints })}
        </MetadataListItem>
        <MetadataListItem label={t('inspections.failedItems')}>{failed.length}</MetadataListItem>
        <MetadataListItem label={t('inspections.criticalItems')}>{critical.length}</MetadataListItem>
      </MetadataList>
      <Items title={t('inspections.criticalItems')} fields={critical} read={read} />
      <Items title={t('inspections.failedItems')} fields={failed} read={read} />
    </SettingsGroup>
  );
}
