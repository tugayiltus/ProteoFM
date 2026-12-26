import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { DeviceProblemBanner } from './DeviceProblemBanner';
import { withOwnName } from './conditions';
import { useDevice } from './useDevice';

const SOUND: MediaStreamConstraints = { audio: true };
/** What the server keeps and a browser can record. */
const RECORDED = [{ type: 'audio/mp4', name: 'recording.m4a' }, { type: 'audio/ogg', name: 'recording.ogg' }] as const;
const LONGEST_MINUTES = 10;
const MINUTE_MS = 60_000;

const recordable = () => ('MediaRecorder' in globalThis ? RECORDED.find(({ type }) => MediaRecorder.isTypeSupported(type)) : undefined);

/** Records a sound with the microphone, which starts only when the person asks for it. Shows nothing where the browser cannot record. */
export function SoundRecorder({ send }: { send: (sound: File) => Promise<unknown> }) {
  const { t } = useTranslation();
  const microphone = useDevice(SOUND);
  const recorder = useRef<MediaRecorder | null>(null);
  const [sound, setSound] = useState<File | null>(null);
  const sending = useMutation({ mutationFn: send });
  const [format] = useState(recordable);
  const { stream } = microphone;

  // Whoever leaves the page throws the recording away. It must not be sent then.
  useEffect(() => () => {
    if (recorder.current) {
      recorder.current.onstop = null;
    }
  }, []);

  useEffect(() => {
    if (!stream) {
      return undefined;
    }

    const timer = setTimeout(() => recorder.current?.stop(), LONGEST_MINUTES * MINUTE_MS);
    return () => clearTimeout(timer);
  }, [stream]);

  if (!format) {
    return null;
  }

  const start = async () => {
    setSound(null);
    sending.reset();
    const opened = await microphone.open();
    if (!opened) {
      return;
    }

    const parts: Blob[] = [];
    try {
      const next = new MediaRecorder(opened, { mimeType: format.type });
      next.ondataavailable = ({ data }) => parts.push(data);
      next.onstop = () => {
        const recorded = withOwnName(new File(parts, format.name, { type: format.type }));
        setSound(recorded);
        microphone.close();
        sending.mutate(recorded);
      };
      next.onerror = (event) => {
        // The browser stops the recorder itself now. What was recorded until then is not sent as if it were whole.
        next.onstop = null;
        microphone.fail(opened, event);
      };
      next.start();
      recorder.current = next;
    } catch (problem) {
      microphone.fail(opened, problem);
    }
  };
  return (
    <VStack gap={3}>
      <DeviceProblemBanner device="microphone" error={microphone.error} />
      <ProblemBanner error={sending.error} />
      <Unconfirmed error={sending.error} />
      {stream && <Text role="status">{t('fieldRules.recording', { minutes: LONGEST_MINUTES })}</Text>}
      <HStack gap={3} wrap="wrap">
        {stream
          ? <Button size="lg" variant="primary" label={t('fieldRules.stopRecording')} onClick={() => recorder.current?.stop()} />
          : <Button size="lg" label={t('fieldRules.startRecording')} isLoading={microphone.isOpening || sending.isPending} onClick={() => void start()} />}
        {sound && sending.isError && <Button size="lg" label={t('fieldRules.sendSoundAgain')} onClick={() => sending.mutate(sound)} />}
      </HStack>
    </VStack>
  );
}
