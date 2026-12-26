import { Button } from '@astryxdesign/core/Button';
import { ProgressBar } from '@astryxdesign/core/ProgressBar';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { useFileSize } from '../files/files';
import { VIDEO_TYPE, type FileItem } from './procedureFiles';

const WHOLE = 100;

const VIDEO_STYLE = { width: '100%', height: 'auto' } as const;

/** Reads a video to its end and tells how much of it is there, in percent. */
async function readVideo(orgId: string, { id, size }: FileItem, signal: AbortSignal, onProgress: (percent: number) => void): Promise<Blob> {
  const stream = await unwrap(api.GET('/api/v1/orgs/{orgId}/files/{id}/content', { params: { path: { orgId, id } }, parseAs: 'stream', signal }));
  const reader = (stream as unknown as ReadableStream<Uint8Array<ArrayBuffer>>).getReader();
  const parts: Uint8Array<ArrayBuffer>[] = [];
  let read = 0;
  for (;;) {
    let part;
    try {
      part = await reader.read();
    } catch (error) {
      throw new ApiError(0, 'network', {}, undefined, { cause: error });
    }

    if (part.done) {
      return new Blob(parts, { type: VIDEO_TYPE });
    }

    parts.push(part.value);
    read += part.value.length;
    onProgress(Math.min(WHOLE, Math.floor((read / size) * WHOLE)));
  }
}

/**
 * A video of a step. The server sends a file only as a whole, so it is read when somebody asks for it, and played from the memory
 * of the browser. Until then it costs nothing, and it never starts by itself.
 */
export function StepVideo({ file }: { file: FileItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const writeSize = useFileSize();
  const [percent, setPercent] = useState(0);
  const [address, setAddress] = useState<string | null>(null);
  const [isBroken, setIsBroken] = useState(false);
  const running = useRef<AbortController | null>(null);
  const player = useRef<HTMLVideoElement>(null);
  const load = useMutation({
    mutationFn: async () => {
      const control = new AbortController();
      running.current = control;
      setPercent(0);
      try {
        const video = await readVideo(orgId, file, control.signal, setPercent);
        // Somebody who has left the page or stopped the loading needs no address any more.
        if (!control.signal.aborted) {
          setAddress(URL.createObjectURL(video));
        }
      } catch (error) {
        if (!control.signal.aborted) {
          throw error;
        }
      }
    },
  });
  useEffect(() => () => running.current?.abort(), []);
  useEffect(() => {
    // The button is gone, and the player takes its place.
    player.current?.focus();
    return () => {
      if (address) {
        URL.revokeObjectURL(address);
      }
    };
  }, [address]);
  if (address) {
    return (
      <VStack gap={1}>
        <video
          ref={player}
          src={address}
          aria-label={file.name}
          style={VIDEO_STYLE}
          controls
          tabIndex={0}
          muted
          playsInline
          onError={() => setIsBroken(true)}
        />
        <Text type="supporting" color="secondary" {...(isBroken && { role: 'alert' })}>
          {t(isBroken ? 'procedures.contents.videoBroken' : 'procedures.contents.videoHelp')}
        </Text>
      </VStack>
    );
  }

  return (
    <VStack gap={2}>
      <ProblemBanner error={load.error} />
      {load.isPending && <ProgressBar label={t('procedures.contents.videoLoading')} value={percent} max={WHOLE} hasValueLabel />}
      <HStack>
        {load.isPending
          ? <Button label={t('common.cancel')} onClick={() => running.current?.abort()} />
          : <Button label={t('procedures.contents.loadVideo', { name: file.name, size: writeSize(file.size) })} onClick={() => load.mutate()} />}
      </HStack>
    </VStack>
  );
}
