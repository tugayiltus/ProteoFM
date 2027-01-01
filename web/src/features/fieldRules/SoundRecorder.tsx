import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { DeviceProblemBanner } from './DeviceProblemBanner';
import { LONGEST_MINUTES, useRecording } from './useRecording';

/** Records a sound with the microphone, which starts only when the person asks for it. Shows nothing where the browser cannot record. */
export function SoundRecorder({ send }: { send: (sound: File) => Promise<unknown> }) {
  const { t } = useTranslation();
  const [sound, setSound] = useState<File | null>(null);
  const sending = useMutation({ mutationFn: send });
  const recording = useRecording((recorded) => {
    setSound(recorded);
    sending.mutate(recorded);
  });
  if (!recording.isPossible) {
    return null;
  }

  const isUnsent = sound !== null && sending.isError;
  const start = async () => {
    setSound(null);
    sending.reset();
    await recording.start();
  };
  return (
    <VStack gap={3}>
      <DeviceProblemBanner device="microphone" error={recording.error} />
      <ProblemBanner error={sending.error} />
      <Unconfirmed error={sending.error} />
      {recording.isRecording && <Text role="status">{t('fieldRules.recording', { minutes: LONGEST_MINUTES })}</Text>}
      <HStack gap={3} wrap="wrap">
        {recording.isRecording
          ? <Button size="lg" variant="primary" label={t('fieldRules.stopRecording')} onClick={recording.stop} />
          : !isUnsent && <Button size="lg" label={t('fieldRules.startRecording')} isLoading={recording.isOpening || sending.isPending} onClick={() => void start()} />}
        {isUnsent && (
          <>
            <Button size="lg" label={t('fieldRules.sendSoundAgain')} onClick={() => sending.mutate(sound)} />
            <ConfirmButton label={t('fieldRules.newRecording')} question={t('fieldRules.newRecordingQuestion')} onConfirm={start} />
          </>
        )}
      </HStack>
    </VStack>
  );
}
