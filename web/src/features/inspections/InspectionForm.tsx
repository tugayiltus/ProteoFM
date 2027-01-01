import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isPassing } from '../../api/queries';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useStickyBar } from '../../shell/useStickyBar';
import { SectionName } from '../procedures/SectionName';
import { stepsOf } from '../procedures/answers';
import { InstructionNotices } from '../translations/InstructionNotices';
import { useInstruction } from '../translations/useInstruction';
import { HandIn } from './HandIn';
import { InspectionQuestion } from './InspectionQuestion';
import type { InspectionDetails, QuestionForm } from './inspections';
import type { useAnswerQueue } from './useAnswerQueue';
import { useEvidenceChanges } from './useEvidenceChanges';
import { FOLLOW_UP, usePending } from './usePending';

/** The width of one column that a phone shows and a thumb reaches, in pixels. */
const COLUMN_WIDTH = 640;
const SIGNATURE = 'signature:';

interface Props {
  inspection: InspectionDetails;
  form: QuestionForm;
  answers: ReturnType<typeof useAnswerQueue>;
}

/** The questions of an inspection for the person who fills it in. The server evaluates every answer. */
export function InspectionForm({ inspection, form, answers: { queue, drafts, forget } }: Props) {
  const { t } = useTranslation();
  const [isChecked, setIsChecked] = useState(false);
  const [pending, onPending] = usePending();
  const { bar, uncover } = useStickyBar();
  const changes = useEvidenceChanges(inspection.id);
  const instruction = useInstruction(form);
  const { read } = instruction;
  const states = new Map(inspection.fields.map((state) => [state.fieldId, state]));
  const waiting = Object.values(drafts);
  const stopped = waiting.filter(({ state }) => state === 'failed' || state === 'conflict').length;
  const canRetry = waiting.some(({ state, error }) => state === 'failed' && isPassing(error));
  const unsaved = [...pending].filter((name) => name !== FOLLOW_UP);
  const isSaved = waiting.length === 0 && unsaved.every((name) => name.startsWith(SIGNATURE));
  return (
    <VStack gap={5} width="100%" maxWidth={COLUMN_WIDTH} onFocus={uncover}>
      <UnsavedChanges isUnsaved={waiting.length > 0 || pending.size > 0} onLeave={forget} />
      {stopped > 0 && (
        <Banner
          status="warning"
          container="card"
          title={t('inspections.save.notSaved', { count: stopped })}
          description={t('inspections.save.stay')}
          endContent={canRetry ? <Button label={t('inspections.save.allAgain')} onClick={() => queue.retryAll()} /> : undefined}
        />
      )}
      <InstructionNotices instruction={instruction} />
      {stepsOf(form.definition.sections, states).map(({ phase, sections }) => (
        <VStack key={phase} gap={5} role="group" aria-label={t(`procedures.phase.${phase}`)}>
          <Heading level={2}>{t(`procedures.phase.${phase}`)}</Heading>
          {sections.map(({ section, fields }) => (
            <VStack key={section.id} gap={5}>
              <Heading level={3}><SectionName section={section} read={read} /></Heading>
              {fields.map((field) => {
                const state = states.get(field.id);
                return state && (
                  <InspectionQuestion
                    key={field.id}
                    field={field}
                    state={state}
                    files={form.files}
                    inspection={inspection}
                    draft={drafts[field.id]}
                    queue={queue}
                    isChecked={isChecked}
                    isSaved={isSaved}
                    changes={changes}
                    onPending={onPending}
                    read={read}
                  />
                );
              })}
            </VStack>
          ))}
        </VStack>
      ))}
      {!isSaved && stopped === 0 && <Text type="supporting" color="secondary">{t('inspections.save.waiting')}</Text>}
      <HandIn
        inspection={inspection}
        form={form}
        isSaved={waiting.length === 0 && unsaved.length === 0}
        isChecked={isChecked}
        onCheck={() => setIsChecked(true)}
        onPending={onPending}
        read={read}
        bar={bar}
      />
    </VStack>
  );
}
