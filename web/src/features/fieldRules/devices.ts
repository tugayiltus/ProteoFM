/** Why there is no picture or sound from the device. */
export type DeviceProblem = 'denied' | 'missing';

export class DeviceError extends Error {
  constructor(readonly reason: DeviceProblem, options?: ErrorOptions) {
    super(reason, options);
    this.name = 'DeviceError';
  }
}

const REFUSED = 'NotAllowedError';

/** Opens the camera or the microphone. The browser asks for its permission now, because the person has just pressed a button. */
export async function openDevice(wanted: MediaStreamConstraints): Promise<MediaStream> {
  // Browsers leave the devices out on a page without encryption.
  if (!('mediaDevices' in navigator)) {
    throw new DeviceError('missing');
  }

  try {
    return await navigator.mediaDevices.getUserMedia(wanted);
  } catch (error) {
    throw new DeviceError(error instanceof DOMException && error.name === REFUSED ? 'denied' : 'missing', { cause: error });
  }
}

/** Lets the device go, so that its light goes out. */
export const closeDevice = (stream: MediaStream) => stream.getTracks().forEach((track) => track.stop());
