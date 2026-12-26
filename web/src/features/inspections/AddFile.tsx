import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { MAX_FILE_SIZE } from '../files/files';
import { useMarkPending, type MarkPending } from './usePending';

interface Props {
  fieldId: string;
  label: string;
  accept: string;
  largestBytes?: number;
  send: (file: File) => Promise<unknown>;
  onPending: MarkPending;
}

/** Sends a file as soon as it is chosen. One that did not arrive stays, so that the same file can be sent again. */
export function AddFile({ fieldId, label, accept, largestBytes = MAX_FILE_SIZE, send, onPending }: Props) {
  const { t } = useTranslation();
  const [file, setFile] = useState<File | null>(null);
  const upload = useMutation({ mutationFn: send, onSuccess: () => setFile(null) });
  useMarkPending(onPending, `file:${fieldId}`, file !== null);
  const choose = (next: File | null) => {
    upload.reset();
    setFile(next);
    if (next) {
      upload.mutate(next);
    }
  };
  return (
    <VStack gap={2}>
      <ProblemBanner error={upload.error} />
      <Unconfirmed error={upload.error} />
      <FileInput
        label={label}
        accept={accept}
        maxSize={largestBytes}
        value={file}
        onChange={(chosen) => choose(Array.isArray(chosen) ? chosen[0] ?? null : chosen)}
        isDisabled={upload.isPending}
      />
      <Text role="status" type="supporting" color="secondary">
        {upload.isPending ? t('inspections.save.saving') : upload.isSuccess ? t('files.saved') : ''}
      </Text>
      {file && upload.isError && (
        <HStack gap={2} wrap="wrap">
          <Button label={t('inspections.evidence.sendAgain')} onClick={() => upload.mutate(file)} />
          <Button label={t('inspections.evidence.giveUp')} variant="ghost" onClick={() => choose(null)} />
        </HStack>
      )}
    </VStack>
  );
}
