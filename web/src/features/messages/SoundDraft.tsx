import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { DeviceProblemBanner } from '../fieldRules/DeviceProblemBanner';
import { LONGEST_MINUTES, useRecording } from '../fieldRules/useRecording';
import { Sound } from './Sound';

/** Records a sound for a message. The person can hear it and throw it away; it leaves the computer only when they add it. */
export function SoundDraft({ add, onWaiting }: {
  add: (sound: File) => Promise<unknown>;
  /** Whether there is a recording that the message does not hold yet. */
  onWaiting: (isWaiting: boolean) => void;
}) {
  const { t } = useTranslation();
  const [sound, setSound] = useState<File | null>(null);
  const adding = useMutation({ mutationFn: add, onSuccess: () => setSound(null) });
  const recording = useRecording(setSound);
  const isWaiting = recording.isRecording || sound !== null;
  useEffect(() => {
    onWaiting(isWaiting);
    return () => onWaiting(false);
  }, [isWaiting, onWaiting]);
  const button = useRef<HTMLButtonElement>(null);
  // Every step takes away the button that was pressed last. The focus goes on to the one that stands in its place.
  useFocusAfter(recording.isOpening, button);
  useFocusAfter(recording.isRecording, button);
  useFocusAfter(sound !== null, button);
  if (!recording.isPossible) {
    return <Text color="secondary">{t('messages.cannotRecord')}</Text>;
  }

  return (
    <VStack gap={3}>
      <DeviceProblemBanner device="microphone" error={recording.error} />
      <ProblemBanner error={adding.error} />
      {recording.isRecording && <Text role="status">{t('fieldRules.recording', { minutes: LONGEST_MINUTES })}</Text>}
      {sound && (
        <>
          <Text>{t('messages.ownRecording')}</Text>
          <Sound name={sound.name} read={() => Promise.resolve(sound)} />
        </>
      )}
      <HStack gap={3} wrap="wrap">
        {recording.isRecording && <Button ref={button} variant="primary" label={t('messages.stopRecording')} onClick={recording.stop} />}
        {sound && (
          <>
            <Button ref={button} label={t('messages.addRecording')} isLoading={adding.isPending} onClick={() => adding.mutate(sound)} />
            <Button
              label={t('messages.discardRecording')}
              variant="ghost"
              isDisabled={adding.isPending}
              onClick={() => {
                adding.reset();
                setSound(null);
              }}
            />
          </>
        )}
        {!sound && !recording.isRecording && (
          <Button ref={button} label={t('messages.record')} isLoading={recording.isOpening} onClick={() => void recording.start()} />
        )}
      </HStack>
    </VStack>
  );
}
