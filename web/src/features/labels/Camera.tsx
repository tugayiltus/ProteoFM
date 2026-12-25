import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import type QrScanner from 'qr-scanner';
import { useEffect, useEffectEvent, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';

const PICTURE_STYLE = { width: '100%', maxWidth: 480, borderRadius: 8 };

function Picture({ onText, onFailure }: { onText: (text: string) => boolean; onFailure: () => void }) {
  const { t } = useTranslation();
  const video = useRef<HTMLVideoElement>(null);
  const read = useEffectEvent(onText);
  const fail = useEffectEvent(onFailure);

  useEffect(() => {
    let scanner: QrScanner | undefined;
    let isGone = false;
    const start = async () => {
      // Browsers leave the camera out on a page without encryption.
      if (!('mediaDevices' in navigator)) {
        throw new Error('This browser gives no access to a camera.');
      }

      const { default: Scanner } = await import('qr-scanner');
      if (isGone || !video.current) {
        return;
      }

      scanner = new Scanner(video.current, ({ data }) => {
        // The camera sees the same code many times a second.
        if (read(data)) {
          scanner?.stop();
        }
      }, { returnDetailedScanResult: true, preferredCamera: 'environment' });
      await scanner.start();
    };

    start().catch(() => {
      if (!isGone) {
        fail();
      }
    });
    return () => {
      isGone = true;
      scanner?.destroy();
    };
  }, []);

  return <video ref={video} aria-label={t('labels.picture')} style={PICTURE_STYLE} muted playsInline />;
}

/** Reads QR codes with the camera, which starts only when the person asks for it. The pictures stay on the device. */
export function Camera({ onText }: { onText: (text: string) => boolean }) {
  const { t } = useTranslation();
  const [state, setState] = useState<'off' | 'on' | 'failed'>('off');
  return (
    <>
      {state === 'failed' && <Banner role="alert" status="warning" container="card" title={t('labels.noCamera')} />}
      {state === 'on' && <Picture onText={onText} onFailure={() => setState('failed')} />}
      <HStack>
        {state === 'on'
          ? <Button label={t('labels.stopCamera')} onClick={() => setState('off')} />
          : <Button label={t('labels.startCamera')} variant="primary" size="lg" onClick={() => setState('on')} />}
      </HStack>
    </>
  );
}
