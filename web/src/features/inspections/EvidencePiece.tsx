import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { limited, LONGEST } from '../procedures/textLimits';
import { EvidenceFile } from './EvidenceFile';
import { PhotoDrawing } from './PhotoDrawing';
import { isPhoto, type Evidence } from './inspections';
import type { useEvidenceChanges } from './useEvidenceChanges';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  piece: Evidence;
  zone: string;
  changes: ReturnType<typeof useEvidenceChanges>;
  onPending: MarkPending;
}

/** One file of a question while the inspection is filled in, with its note. */
export function EvidencePiece({ piece, zone, changes, onPending }: Props) {
  const { t } = useTranslation();
  const [note, setNote] = useState<string | null>(null);
  const [isDrawing, setIsDrawing] = useState(false);
  const saved = piece.note ?? '';
  const text = note ?? saved;
  const isChanged = text.trim() !== saved;
  const save = useMutation({ mutationFn: () => changes.note(piece, text.trim() || null), onSuccess: () => setNote(null) });
  const reload = useMutation({
    mutationFn: changes.read,
    onSuccess: () => {
      setNote(null);
      save.reset();
    },
  });
  useMarkPending(onPending, `note:${piece.id}`, isChanged);
  const { file } = piece;
  const name = file?.name ?? '';
  return (
    <VStack gap={2} role="group" aria-label={t('inspections.evidence.one', { name })}>
      <EvidenceFile piece={piece} zone={zone} />
      <ProblemBanner
        error={save.error ?? reload.error}
        endContent={isConflict(save.error)
          ? <Button label={t('common.reload')} isLoading={reload.isPending} onClick={() => reload.mutate()} />
          : undefined}
      />
      <Unconfirmed error={save.error} />
      <TextInput
        label={t('inspections.evidence.note')}
        {...limited({ value: text, onChange: setNote }, LONGEST.note)}
      />
      <HStack gap={2} wrap="wrap">
        {isChanged && <Button label={t('inspections.evidence.saveNote')} variant="primary" isLoading={save.isPending} onClick={() => save.mutate()} />}
        {file && isPhoto(file) && file.scanState === 'Clean' && piece.originalId === null && !isDrawing && (
          <Button label={t('inspections.evidence.draw')} onClick={() => setIsDrawing(true)} />
        )}
        <ConfirmButton
          label={t('files.delete', { name })}
          question={t('inspections.evidence.removeQuestion')}
          onConfirm={() => changes.remove(piece.id)}
          isRepeatable
        />
      </HStack>
      {file && isDrawing && (
        <PhotoDrawing
          photo={file}
          add={async (marked) => {
            const { evidence } = await changes.add(piece.fieldId, marked, piece.id);
            return evidence.filter(({ originalId }) => originalId === piece.id)
              .sort((one, other) => other.createdAt.localeCompare(one.createdAt))[0]?.id;
          }}
          keep={changes.keepMarks}
          remove={changes.remove}
          onPending={onPending}
          onClose={() => setIsDrawing(false)}
        />
      )}
    </VStack>
  );
}
