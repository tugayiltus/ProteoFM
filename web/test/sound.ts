import { Blob as NodeBlob, File as NodeFile } from 'node:buffer';
import { vi } from 'vitest';

/** Lets a page of jsdom send files and play sounds. Call it before each test, and takeSound after it. */
export function giveSound() {
  // Vitest cannot send a file of jsdom as a request body.
  vi.stubGlobal('File', NodeFile);
  vi.stubGlobal('Blob', NodeBlob);
  URL.createObjectURL = () => 'blob:sound';
  URL.revokeObjectURL = () => undefined;
  // jsdom plays nothing.
  vi.spyOn(HTMLMediaElement.prototype, 'play').mockImplementation(function play(this: HTMLMediaElement) {
    this.dispatchEvent(new Event('play'));
    return Promise.resolve();
  });
  vi.spyOn(HTMLMediaElement.prototype, 'pause').mockImplementation(function pause(this: HTMLMediaElement) {
    this.dispatchEvent(new Event('pause'));
  });
}

export function takeSound() {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  Reflect.deleteProperty(navigator, 'mediaDevices');
  Reflect.deleteProperty(URL, 'createObjectURL');
  Reflect.deleteProperty(URL, 'revokeObjectURL');
}

/** Gives the browser a microphone that records "hum". */
export function giveMicrophone() {
  const getUserMedia = vi.fn(() => Promise.resolve({ getTracks: () => [{ stop: () => undefined }] }));
  Object.defineProperty(navigator, 'mediaDevices', { configurable: true, value: { getUserMedia } });
  vi.stubGlobal('MediaRecorder', class {
    static isTypeSupported = () => true;
    ondataavailable: ((event: { data: Blob }) => void) | null = null;
    onstop: (() => void) | null = null;
    start = () => undefined;
    stop = () => {
      this.ondataavailable?.({ data: new Blob(['hum']) });
      this.onstop?.();
    };
  });
  return getUserMedia;
}
