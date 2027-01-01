import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { SignatureField, type Signature } from '../evidence/SignatureField';
import { pictureOfName, pictureOfSignature } from '../evidence/signaturePicture';
import { limited, LONGEST } from '../procedures/textLimits';
import { SignatureEvidence } from './SignatureEvidence';
import type { InspectionDetails } from './inspections';
import type { useEvidenceChanges } from './useEvidenceChanges';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  fieldId: string;
  inspection: InspectionDetails;
  /** Whether everything else is saved. Only then does the person sign what the server has. */
  isSaved: boolean;
  changes: ReturnType<typeof useEvidenceChanges>;
  onPending: MarkPending;
}

/** What was made of a signature. A second try sends the same picture, or only the words when the picture has arrived. */
interface Made {
  signature: Signature;
  file: File;
  /** The files that the question had before. */
  known: ReadonlySet<string>;
  piece: string | null;
}

const makePicture = (signature: Signature) => (
  signature.kind === 'drawn' ? pictureOfSignature(signature.strokes) : pictureOfName(signature.name)
);

/** The signature under the answers as they are now. When an answer changes later, the person signs again. */
export function SignatureAnswer({ fieldId, inspection, isSaved, changes, onPending }: Props) {
  const { t } = useTranslation();
  const [signature, setSignature] = useState<Signature | null>(null);
  const [role, setRole] = useState('');
  /** Another key gives an empty field after the signature is saved. */
  const [round, setRound] = useState(0);
  const [made, setMade] = useState<Made | null>(null);
  const pieces = inspection.evidence.filter((piece) => piece.fieldId === fieldId && piece.removedAt === null);
  const isSigned = pieces.some((piece) => piece.signature?.isCurrent);
  const declaration = t('inspections.signature.declaration', { title: inspection.item.procedure.title });
  const { answersVersion } = inspection;
  const sign = useMutation({
    mutationFn: async (given: Signature) => {
      const attempt = made?.signature === given
        ? made
        : { signature: given, file: await makePicture(given), known: new Set(pieces.map(({ id }) => id)), piece: null };
      setMade(attempt);
      let { piece } = attempt;
      if (piece === null) {
        const { evidence } = await changes.add(fieldId, attempt.file);
        piece = evidence.find((one) => one.fieldId === fieldId && one.signature === null && !attempt.known.has(one.id))?.id ?? null;
        if (piece === null) {
          throw new Error('The picture of the signature is not in the inspection.');
        }

        setMade({ ...attempt, piece });
      }

      try {
        await changes.sign(piece, answersVersion, role.trim(), declaration);
      } catch (error) {
        if (isConflict(error)) {
          // The person has to see the answers of now before they sign them.
          await changes.read();
        }

        throw error;
      }
    },
    onSuccess: () => {
      setMade(null);
      setSignature(null);
      setRound((count) => count + 1);
    },
  });
  useMarkPending(onPending, `signature:${fieldId}`, signature !== null);
  const isComplete = signature !== null && role.trim() !== '';
  return (
    <VStack gap={4}>
      {pieces.map((piece) => (piece.signature
        ? <SignatureEvidence key={piece.id} piece={piece} zone={inspection.item.timeZone} />
        : !sign.isPending && piece.id !== made?.piece && (
          <VStack key={piece.id} gap={1}>
            <Text>{t('inspections.signature.unfinished')}</Text>
            <ConfirmButton
              label={t('inspections.signature.removeUnfinished')}
              question={t('inspections.evidence.removeQuestion')}
              onConfirm={() => changes.remove(piece.id)}
              isRepeatable
            />
          </VStack>
        )))}
      {!isSigned && (
        <VStack gap={3}>
          <SignatureField key={round} declaration={declaration} onChange={setSignature} />
          <TextInput
            label={t('inspections.signature.role')}
            description={t('inspections.signature.roleHelp')}
            isRequired
            {...limited({ value: role, onChange: setRole }, LONGEST.title)}
          />
          <ProblemBanner error={sign.error} texts={{ 'version.conflict': t('inspections.signature.answersChanged') }} />
          <Unconfirmed error={sign.error} />
          {!isSaved && <Text color="secondary">{t('inspections.signature.saveFirst')}</Text>}
          {isSaved && !isComplete && <Text color="secondary">{t('inspections.signature.completeFirst')}</Text>}
          <HStack>
            <Button
              label={t('inspections.signature.sign')}
              variant="primary"
              isDisabled={!isComplete || !isSaved}
              isLoading={sign.isPending}
              onClick={() => signature && sign.mutate(signature)}
            />
          </HStack>
        </VStack>
      )}
    </VStack>
  );
}
