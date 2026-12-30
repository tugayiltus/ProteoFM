import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { SectionName } from '../procedures/SectionName';
import { isAnswer, stepsOf } from '../procedures/answers';
import { isOfType, type Field } from '../procedures/definition';
import { readLabel, readOptions, type ReadPart } from '../procedures/readPart';
import { EvidenceFile } from './EvidenceFile';
import { SignatureEvidence } from './SignatureEvidence';
import { StepReviewers } from './StepReview';
import type { InspectionDetails, QuestionForm } from './inspections';
import { questionId } from './questionId';
import { useAnswerText } from './useAnswerText';

/** One question with its answer and its files, to read only. What a person wrote stays as it is. */
function Reading({ field, inspection, read }: { field: Field; inspection: InspectionDetails; read: ReadPart }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const write = useAnswerText();
  const { item: { timeZone }, answers, result } = inspection;
  const given = answers.find(({ fieldId }) => fieldId === field.id);
  const pieces = inspection.evidence.filter((piece) => piece.fieldId === field.id && piece.removedAt === null);
  const isOwnKind = isOfType(field, 'photo', 'sound', 'file', 'signature');
  const label = readLabel(field, read);
  const answerLang = given?.answer && isAnswer(given.answer, 'choice') ? readOptions(field, read)[0]?.lang : undefined;
  return (
    <VStack id={questionId(field.id)} tabIndex={-1} gap={1} role="group" aria-label={label.text}>
      <Text type="label"><span lang={label.lang}>{label.text}</span></Text>
      {given?.answer
        ? (
          <>
            <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
              <span lang={answerLang}>{write(field, given.answer, read)}</span>
            </Text>
            <Text type="supporting" color="secondary">
              {t('inspections.answered', { name: given.answeredByName ?? '–', time: dateTimeIn(timeZone, given.answeredAt) })}
            </Text>
          </>
        )
        : !(isOwnKind && pieces.length > 0) && !isOfType(field, 'picture') && <Text color="secondary">{t('inspections.noAnswer')}</Text>}
      <StepReviewers field={field} inspection={inspection} />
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
export function InspectionReading({ inspection, form, read }: { inspection: InspectionDetails; form: QuestionForm; read: ReadPart }) {
  const { t } = useTranslation();
  const states = new Map(inspection.fields.map((state) => [state.fieldId, state]));
  return (
    <VStack gap={5}>
      {stepsOf(form.definition.sections, states).map(({ phase, sections }) => (
        <VStack key={phase} gap={4} role="group" aria-label={t(`procedures.phase.${phase}`)}>
          <Heading level={2}>{t(`procedures.phase.${phase}`)}</Heading>
          {sections.map(({ section, fields }) => (
            <VStack key={section.id} gap={4}>
              <Heading level={3}><SectionName section={section} read={read} /></Heading>
              {fields.map((field) => <Reading key={field.id} field={field} inspection={inspection} read={read} />)}
            </VStack>
          ))}
        </VStack>
      ))}
    </VStack>
  );
}
