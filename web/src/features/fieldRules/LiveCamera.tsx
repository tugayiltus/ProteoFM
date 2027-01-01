import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { bytesOf, newPaper } from '../evidence/pictures';
import { DeviceProblemBanner } from './DeviceProblemBanner';
import { withOwnName } from './conditions';
import { useDevice } from './useDevice';

const BACK_CAMERA: MediaStreamConstraints = { video: { facingMode: 'environment' } };
const PICTURE_STYLE = { width: '100%', maxWidth: 480, borderRadius: 8 };
const PICTURE_TYPE = 'image/jpeg';
const QUALITY = 0.92;

async function pictureOf(video: HTMLVideoElement): Promise<File> {
  const { canvas, paper } = newPaper({ width: video.videoWidth, height: video.videoHeight });
  paper.drawImage(video, 0, 0);
  return withOwnName(new File([await bytesOf(canvas, PICTURE_TYPE, QUALITY)], 'camera.jpg', { type: PICTURE_TYPE }));
}

interface Props {
  send: (picture: File) => Promise<unknown>;
  /** What is offered when there is no camera to use. */
  otherwise: ReactNode;
}

/** Takes one picture with the camera of the device. The camera starts only when the person asks for it. */
export function LiveCamera({ send, otherwise }: Props) {
  const { t } = useTranslation();
  const video = useRef<HTMLVideoElement>(null);
  const camera = useDevice(BACK_CAMERA);
  const [isReady, setIsReady] = useState(false);
  // A picture whose way was interrupted is sent again as it is. It is not taken a second time.
  const [picture, setPicture] = useState<File | null>(null);
  const sending = useMutation({ mutationFn: send });
  const { stream } = camera;
  const isUnsent = picture !== null && sending.isError;

  useEffect(() => {
    if (video.current) {
      video.current.srcObject = stream;
    }
  }, [stream]);

  const take = useMutation({
    mutationFn: async (source: HTMLVideoElement) => {
      const taken = await pictureOf(source);
      setPicture(taken);
      camera.close();
      setIsReady(false);
      sending.mutate(taken);
    },
  });
  const start = async () => {
    // The new stream has shown nothing yet. A picture of it would be empty.
    setIsReady(false);
    setPicture(null);
    sending.reset();
    take.reset();
    await camera.open();
  };
  return (
    <VStack gap={3}>
      <DeviceProblemBanner device="camera" error={camera.error} />
      <ProblemBanner error={take.error ?? sending.error} />
      <Unconfirmed error={sending.error} />
      {stream && (
        <video
          ref={video}
          aria-label={t('fieldRules.cameraPicture')}
          style={PICTURE_STYLE}
          onLoadedMetadata={() => setIsReady(true)}
          autoPlay
          muted
          playsInline
        />
      )}
      <HStack gap={3} wrap="wrap">
        {stream ? (
          <>
            <Button
              size="lg"
              variant="primary"
              label={t('fieldRules.takePicture')}
              isDisabled={!isReady}
              isLoading={take.isPending}
              onClick={() => video.current && take.mutate(video.current)}
            />
            <Button size="lg" label={t('fieldRules.closeCamera')} onClick={camera.close} />
          </>
        ) : !isUnsent && (
          <Button size="lg" label={t('fieldRules.openCamera')} isLoading={camera.isOpening || sending.isPending} onClick={() => void start()} />
        )}
        {isUnsent && (
          <>
            <Button size="lg" label={t('fieldRules.sendPictureAgain')} onClick={() => sending.mutate(picture)} />
            <ConfirmButton label={t('fieldRules.newPicture')} question={t('fieldRules.newPictureQuestion')} onConfirm={start} />
          </>
        )}
      </HStack>
      {camera.error !== null && otherwise}
    </VStack>
  );
}
