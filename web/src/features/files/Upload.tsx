import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { MAX_FILE_SIZE } from './files';

interface Props {
  label: string;
  help: string;
  accept: string;
  /** What to say about a file of a wrong type, where other types are possible than usual. */
  wrongType?: string;
  send: (file: File) => Promise<unknown>;
  /** The server knows a file that is sent again, so a lost connection never leads to a second copy. */
  isRepeatable?: boolean;
  /** Without it only the answer to the last file stays, so that a refusal is explained although nothing can be sent any more. */
  isOffered?: boolean;
}

/** Chooses one file and sends it. A file that was refused stays chosen, so that it can be sent again. */
export function Upload({ label, help, accept, wrongType, send, isRepeatable = false, isOffered = true }: Props) {
  const { t } = useTranslation();
  const [file, setFile] = useState<File | null>(null);
  const upload = useMutation({ mutationFn: send, onSuccess: () => setFile(null) });
  const choose = (chosen: File | File[] | null) => {
    upload.reset();
    setFile(Array.isArray(chosen) ? chosen[0] ?? null : chosen);
  };
  return (
    <VStack gap={3}>
      <ProblemBanner error={upload.error} {...(wrongType && { texts: { 'file.type': wrongType } })} />
      {isRepeatable && <Unconfirmed error={upload.error} canRepeat={isOffered} />}
      {upload.isSuccess && <Done text={t('files.saved')} />}
      {isOffered && (
        <>
          <FileInput
            label={label}
            description={help}
            accept={accept}
            maxSize={MAX_FILE_SIZE}
            value={file}
            onChange={choose}
            isDisabled={upload.isPending}
          />
          <HStack>
            <Button label={t('files.upload')} isDisabled={!file} isLoading={upload.isPending} onClick={() => file && upload.mutate(file)} />
          </HStack>
        </>
      )}
    </VStack>
  );
}
