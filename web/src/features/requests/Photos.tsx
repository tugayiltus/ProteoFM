import { HStack, VStack } from '@astryxdesign/core/Stack';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { thumbnailAddress } from '../files/files';

const PREVIEW_SIZE = 96;

/** The photos of a request. Each one opens in full size after its check. */
export function Photos({ files }: { files: components['schemas']['PortalFile'][] }) {
  const orgId = useOrgId();
  return (
    <HStack gap={3} wrap="wrap">
      {files.map((file) => (
        <VStack key={file.id} gap={1}>
          {file.scanState === 'Clean' && (
            <img
              src={thumbnailAddress(orgId, file.id)}
              alt=""
              width={PREVIEW_SIZE}
              height={PREVIEW_SIZE}
              loading="lazy"
              style={{ objectFit: 'cover' }}
            />
          )}
          <FileLink file={file} />
        </VStack>
      ))}
    </HStack>
  );
}
