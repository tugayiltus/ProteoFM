import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';

const BYTES_PER_KILOBYTE = 1000;
const BYTES_PER_MEGABYTE = 1_000_000;

export const MAX_FILE_SIZE = 20 * 1024 * 1024;

export const IMAGE_TYPES = 'image/jpeg,image/png,image/webp';
export const DOCUMENT_TYPES = `${IMAGE_TYPES},application/pdf`;
export const SOUND_TYPES = 'audio/mpeg,audio/mp4,audio/ogg,audio/wav';

export const contentAddress = (orgId: string, id: string) => `/api/v1/orgs/${orgId}/files/${id}/content`;
export const thumbnailAddress = (orgId: string, id: string) => `/api/v1/orgs/${orgId}/files/${id}/thumbnail`;

const CHECK_PAUSE = 5000;

/** The time to the next reading in milliseconds, as long as the check of a file has no end yet. */
export const pauseWhileChecked = (states: (components['schemas']['FileScanState'] | null)[] = []) => (
  states.some((state) => state === 'Waiting' || state === 'Failed') ? CHECK_PAUSE : false
);

/** The options that send a file unchanged as the body. The contract only knows the body as text. */
export const fileBody = (file: File) => ({
  body: file.name,
  bodySerializer: () => file,
  headers: { 'Content-Type': file.type || 'application/octet-stream' },
});

/** Writes a number of bytes as people know it from their computer. */
export function useFileSize() {
  const { i18n } = useTranslation();
  return (bytes: number) => {
    const isLarge = bytes >= BYTES_PER_MEGABYTE;
    return new Intl.NumberFormat(i18n.language, {
      style: 'unit',
      unit: isLarge ? 'megabyte' : 'kilobyte',
      maximumFractionDigits: isLarge ? 1 : 0,
    }).format(bytes / (isLarge ? BYTES_PER_MEGABYTE : BYTES_PER_KILOBYTE));
  };
}
