import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';

/** Stopping before the sound has begun ends the start of the browser with this error. It is what the person wanted. */
const STOPPED = 'AbortError';

/** Plays a sound from the memory of the browser. The security policy allows sound from nowhere else. */
export function Sound({ name, read }: { name: string; read: () => Promise<Blob> }) {
  const { t } = useTranslation();
  const player = useRef<HTMLAudioElement | null>(null);
  const isShown = useRef(true);
  const [isPlaying, setIsPlaying] = useState(false);
  const { mutate: play, error, isPending } = useMutation({
    mutationFn: async () => {
      if (!player.current) {
        const sound = await read();
        // Somebody who has left the page wants to hear nothing any more.
        if (!isShown.current) {
          return;
        }

        player.current = new Audio(URL.createObjectURL(sound));
        player.current.onplay = () => setIsPlaying(true);
        player.current.onpause = () => setIsPlaying(false);
      }

      await player.current.play();
    },
  });
  useEffect(() => {
    isShown.current = true;
    return () => {
      isShown.current = false;
      if (player.current) {
        player.current.pause();
        URL.revokeObjectURL(player.current.src);
        player.current = null;
      }
    };
  }, []);
  const isRefused = error !== null && !(error instanceof ApiError) && error.name !== STOPPED;
  return (
    <VStack gap={1}>
      <HStack>
        <Button
          size="sm"
          label={t(isPlaying ? 'messages.stopListening' : 'messages.listen', { name })}
          isLoading={isPending && !isPlaying}
          onClick={() => (isPlaying ? player.current?.pause() : play())}
        />
      </HStack>
      {error instanceof ApiError && <ProblemBanner error={error} />}
      {isRefused && <Text type="supporting" role="alert">{t('messages.cannotPlay')}</Text>}
    </VStack>
  );
}
