import { useEffect, useRef, useState } from 'react';
import { withOwnName } from './conditions';
import { useDevice } from './useDevice';

const SOUND: MediaStreamConstraints = { audio: true };
/** What the server keeps and a browser can record. */
const RECORDED = [{ type: 'audio/mp4', name: 'recording.m4a' }, { type: 'audio/ogg', name: 'recording.ogg' }] as const;
const MINUTE_MS = 60_000;
export const LONGEST_MINUTES = 10;

const recordable = () => ('MediaRecorder' in globalThis ? RECORDED.find(({ type }) => MediaRecorder.isTypeSupported(type)) : undefined);

/** Records a sound with the microphone, which starts only when the person asks for it. */
export function useRecording(onRecorded: (sound: File) => void) {
  const microphone = useDevice(SOUND);
  const recorder = useRef<MediaRecorder | null>(null);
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

  const start = async () => {
    const opened = await microphone.open();
    if (!opened || !format) {
      return;
    }

    const parts: Blob[] = [];
    try {
      const next = new MediaRecorder(opened, { mimeType: format.type });
      next.ondataavailable = ({ data }) => parts.push(data);
      next.onstop = () => {
        microphone.close();
        onRecorded(withOwnName(new File(parts, format.name, { type: format.type })));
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

  return {
    /** Whether the browser can record at all. */
    isPossible: format !== undefined,
    isRecording: stream !== null,
    isOpening: microphone.isOpening,
    error: microphone.error,
    start,
    stop: () => recorder.current?.stop(),
  };
}
