import { HStack, VStack } from '@astryxdesign/core/Stack';
import { api, unwrap } from '../../api/client';
import { useOrgId } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { thumbnailAddress } from '../files/files';
import { Sound } from './Sound';
import type { FileItem } from './messages';

const PREVIEW_SIZE = 96;
const SOUND = 'audio/';

/** A picture, a document or a sound in a message. It opens only after the check, and until then it says what holds it back. */
export function MessageFile({ file }: { file: FileItem }) {
  const orgId = useOrgId();
  const read = () => unwrap(api.GET('/api/v1/orgs/{orgId}/files/{id}/content', { params: { path: { orgId, id: file.id } }, parseAs: 'blob' }));
  const isClean = file.scanState === 'Clean';
  return (
    <VStack gap={2}>
      <HStack gap={3} vAlign="center">
        {isClean && file.hasThumbnail && (
          <img src={thumbnailAddress(orgId, file.id)} alt="" width={PREVIEW_SIZE} height={PREVIEW_SIZE} loading="lazy" style={{ objectFit: 'cover' }} />
        )}
        <FileLink file={file} />
      </HStack>
      {isClean && file.contentType.startsWith(SOUND) && <Sound name={file.name} read={read} />}
    </VStack>
  );
}
