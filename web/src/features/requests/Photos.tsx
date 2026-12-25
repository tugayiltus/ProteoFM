import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { contentAddress, thumbnailAddress } from '../files/files';

const PREVIEW_SIZE = 96;

/** The photos of a request. Each one opens in full size. */
export function Photos({ files }: { files: components['schemas']['PortalFile'][] }) {
  const orgId = useOrgId();
  return (
    <HStack gap={3} wrap="wrap">
      {files.map(({ id, name }) => (
        <VStack key={id} gap={1}>
          <img src={thumbnailAddress(orgId, id)} alt="" width={PREVIEW_SIZE} height={PREVIEW_SIZE} loading="lazy" style={{ objectFit: 'cover' }} />
          <Link href={contentAddress(orgId, id)}>{name}</Link>
        </VStack>
      ))}
    </HStack>
  );
}
