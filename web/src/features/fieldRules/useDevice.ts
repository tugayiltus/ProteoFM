import { useEffect, useRef, useState } from 'react';
import { closeDevice, openDevice } from './devices';

/** One open camera or microphone. It is closed when the part of the page goes away, also while the browser still asks. */
export function useDevice(wanted: MediaStreamConstraints) {
  const [stream, setStream] = useState<MediaStream | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [isOpening, setIsOpening] = useState(false);
  const isHere = useRef(false);

  useEffect(() => {
    isHere.current = true;
    return () => {
      isHere.current = false;
    };
  }, []);

  useEffect(() => (stream ? () => closeDevice(stream) : undefined), [stream]);

  /** Gives nothing when the device was refused, or when the person has left meanwhile. */
  const open = async () => {
    setError(null);
    setIsOpening(true);
    try {
      const opened = await openDevice(wanted);
      if (!isHere.current) {
        closeDevice(opened);
        return null;
      }

      setStream(opened);
      return opened;
    } catch (problem) {
      setError(problem);
      return null;
    } finally {
      setIsOpening(false);
    }
  };

  return { stream, error, isOpening, open, close: () => setStream(null) };
}
