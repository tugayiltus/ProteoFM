import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { stepsOf } from '../procedures/answers';
import { isOfType, labelOf, type Field } from '../procedures/definition';
import { EvidenceFile } from './EvidenceFile';
import { SignatureEvidence } from './SignatureEvidence';
import type { InspectionDetails, QuestionForm } from './inspections';
import { questionId } from './questionId';
import { useAnswerText } from './useAnswerText';

/** One question with its answer and its files, to read only. */
function Reading({ field, inspection }: { field: Field; inspection: InspectionDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const write = useAnswerText();
  const { item: { timeZone }, answers, result } = inspection;
  const given = answers.find(({ fieldId }) => fieldId === field.id);
  const pieces = inspection.evidence.filter((piece) => piece.fieldId === field.id && piece.removedAt === null);
  const isOwnKind = isOfType(field, 'photo', 'sound', 'file', 'signature');
  return (
    <VStack id={questionId(field.id)} tabIndex={-1} gap={1} role="group" aria-label={labelOf(field)}>
      <Text type="label">{labelOf(field)}</Text>
      {given?.answer
        ? (
          <>
            <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{write(field, given.answer)}</Text>
            <Text type="supporting" color="secondary">
              {t('inspections.answered', { name: given.answeredByName ?? '–', time: dateTimeIn(timeZone, given.answeredAt) })}
            </Text>
          </>
        )
        : !(isOwnKind && pieces.length > 0) && !isOfType(field, 'picture') && <Text color="secondary">{t('inspections.noAnswer')}</Text>}
      <HStack gap={1} wrap="wrap">
        {result.failedFieldIds.includes(field.id) && <Badge variant="error" label={t('inspections.failed')} />}
        {result.criticalFieldIds.includes(field.id) && <Badge variant="error" label={t('inspections.critical')} />}
      </HStack>
      {pieces.map((piece) => (piece.signature
        ? <SignatureEvidence key={piece.id} piece={piece} zone={timeZone} />
        : (
          <VStack key={piece.id} gap={1}>
            <EvidenceFile piece={piece} zone={timeZone} />
            {piece.note && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{piece.note}</Text>}
          </VStack>
        )))}
    </VStack>
  );
}

/** The answers of an inspection for somebody who does not fill it in, or after it was handed in. */
export function InspectionReading({ inspection, form }: { inspection: InspectionDetails; form: QuestionForm }) {
  const { t } = useTranslation();
  const states = new Map(inspection.fields.map((state) => [state.fieldId, state]));
  return (
    <VStack gap={5}>
      {stepsOf(form.definition.sections, states).map(({ phase, sections }) => (
        <VStack key={phase} gap={4} role="group" aria-label={t(`procedures.phase.${phase}`)}>
          <Heading level={2}>{t(`procedures.phase.${phase}`)}</Heading>
          {sections.map(({ section, fields }) => (
            <VStack key={section.id} gap={4}>
              <Heading level={3}>{[section.number, section.code, section.title].filter(Boolean).join(' ')}</Heading>
              {fields.map((field) => <Reading key={field.id} field={field} inspection={inspection} />)}
            </VStack>
          ))}
        </VStack>
      ))}
    </VStack>
  );
}
