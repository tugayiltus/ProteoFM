import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { DOCUMENT_TYPES } from '../files/files';
import { AnswerField } from '../procedures/AnswerField';
import { StepContents } from '../procedures/StepContents';
import { isAnswer, type Answer, type FieldState } from '../procedures/answers';
import { hasContents, isOfType, type Field } from '../procedures/definition';
import type { FileItem } from '../procedures/procedureFiles';
import { readInstructions, readLabel, type ReadPart } from '../procedures/readPart';
import { AddFile } from './AddFile';
import { EvidencePiece } from './EvidencePiece';
import { NotApplicable } from './NotApplicable';
import { PositionInput } from './PositionInput';
import { SaveState } from './SaveState';
import { SignatureAnswer } from './SignatureAnswer';
import { StepReview } from './StepReview';
import { TYPING_PAUSE_MS, type AnswerQueue, type Draft } from './answerQueue';
import type { InspectionDetails } from './inspections';
import { questionId } from './questionId';
import type { useEvidenceChanges } from './useEvidenceChanges';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  field: Field;
  state: FieldState;
  /** The files that the form itself shows. */
  files: FileItem[];
  inspection: InspectionDetails;
  draft: Draft | undefined;
  queue: AnswerQueue;
  /** Whether a missing answer is already named. */
  isChecked: boolean;
  /** Whether everything but the signatures is saved. */
  isSaved: boolean;
  changes: ReturnType<typeof useEvidenceChanges>;
  onPending: MarkPending;
  /** The texts of the question as the person reads them. */
  read: ReadPart;
}

const NO_ENTRY = {};

/** One question while the inspection is filled in: its answer, its files, and whether they have reached the server. */
export function InspectionQuestion({ field, state, files, inspection, draft, queue, isChecked, isSaved, changes, onPending, read }: Props) {
  const { t } = useTranslation();
  const [isWithout, setIsWithout] = useState(false);
  /** The answer that the reason took the place of. It comes back when the question applies after all. */
  const [before, setBefore] = useState<Answer | null>(null);
  const [isAdding, setIsAdding] = useState(false);
  const [isUnread, setIsUnread] = useState(false);
  const { text: label, lang } = readLabel(field, read);
  const instructions = readInstructions(field, read);
  const saved = inspection.answers.find(({ fieldId }) => fieldId === field.id);
  const answer = (draft ? draft.answer : saved?.answer) ?? undefined;
  const without = isAnswer(answer, 'notApplicable') ? answer : null;
  const pieces = inspection.evidence.filter((piece) => piece.fieldId === field.id && piece.removedAt === null);
  const isMedia = isOfType(field, 'photo', 'sound', 'file');
  const isSignature = isOfType(field, 'signature');
  const isPlace = isOfType(field, 'place');
  const isOwnKind = isMedia || isSignature || isPlace;
  const isNotApplicable = without !== null || isWithout;
  // Until the reason is there, the server still counts the answer from before.
  const isReasonMissing = isNotApplicable && without === null;
  useMarkPending(onPending, `reason:${field.id}`, isReasonMissing);
  // A date keeps a text that is no day to itself, and the server still has the answer from before.
  useMarkPending(onPending, `entry:${field.id}`, isUnread);
  const give = (next: Answer | null, pause = 0) => queue.change(field.id, next, saved?.version ?? 0, pause);
  const chooseWithout = (isChosen: boolean) => {
    setIsWithout(isChosen);
    if (isChosen) {
      setBefore(answer ?? null);
    } else if (without || (before && !answer)) {
      give(before);
    }
  };
  const isTyped = isOfType(field, 'text', 'barcode', 'number', 'score');
  const canBeWithout = (field.mayBeNotApplicable === true || isPlace) && (pieces.length === 0 || isNotApplicable);
  const fault = state.fault && (state.fault !== 'Missing' || isChecked) ? state.fault : null;
  const showsFiles = !isSignature && !isOfType(field, 'picture');
  return (
    <VStack id={questionId(field.id)} tabIndex={-1} gap={2} role="group" aria-label={label}>
      {(isOwnKind || isNotApplicable) && (
        <>
          <Text type="label"><span lang={lang}>{state.isRequired ? t('inspections.required', { label }) : label}</span></Text>
          {instructions && <Text type="supporting" color="secondary"><span lang={instructions.lang}>{instructions.text}</span></Text>}
          {fault && <Banner status="error" container="card" title={t(`procedures.answerFaults.${fault}`)} />}
        </>
      )}
      {!isNotApplicable && !isOwnKind && (
        <AnswerField
          field={field}
          state={state}
          answer={answer}
          isChecked={isChecked}
          entry={NO_ENTRY}
          read={read}
          onEntry={() => undefined}
          onEntryErrorChange={(error) => setIsUnread(error !== null)}
          onAnswer={(next) => give(next, isTyped ? TYPING_PAUSE_MS : 0)}
        />
      )}
      {hasContents(field) && <StepContents field={field} files={files} read={read} />}
      {field.mustReview && <StepReview field={field} inspection={inspection} isChecked={isChecked} />}
      {!isNotApplicable && isPlace && <PositionInput field={field} answer={answer} onAnswer={give} />}
      {!isNotApplicable && isSignature && (
        <SignatureAnswer fieldId={field.id} inspection={inspection} isSaved={isSaved} changes={changes} onPending={onPending} />
      )}
      {canBeWithout && (
        <NotApplicable
          fieldId={field.id}
          label={label}
          isChosen={isNotApplicable}
          reason={without?.reason ?? ''}
          onChoose={chooseWithout}
          onAnswer={(next) => {
            setIsWithout(true);
            give(next, TYPING_PAUSE_MS);
          }}
        />
      )}
      {(draft || !(isReasonMissing || isUnread)) && <SaveState field={field} draft={draft} saved={saved} queue={queue} read={read} />}
      {showsFiles && pieces.map((piece) => (
        <EvidencePiece key={piece.id} piece={piece} zone={inspection.item.timeZone} changes={changes} onPending={onPending} />
      ))}
      {showsFiles && !isNotApplicable && (isMedia || isAdding || pieces.length > 0 ? (
        <AddFile
          fieldId={field.id}
          label={isMedia ? t('inspections.evidence.addTo', { label }) : t('inspections.evidence.photoFor', { label })}
          accept={isMedia ? field.contentTypes.join(',') : DOCUMENT_TYPES}
          {...(isMedia && { largestBytes: field.largestBytes })}
          send={(file) => changes.add(field.id, file)}
          onPending={onPending}
        />
      ) : (
        <HStack>
          <Button label={t('inspections.evidence.photoFor', { label })} variant="ghost" onClick={() => setIsAdding(true)}>
            {t('inspections.evidence.photo')}
          </Button>
        </HStack>
      ))}
    </VStack>
  );
}
