import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { isAllowedSomewhere } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { thumbnailAddress } from '../files/files';
import { workOrderAddress } from '../workOrders/workOrders';
import { partAddress } from './parts';

/** Two parts can have the same name, so the SKU always stands under it. */
export function PartName({ id, sku, name, isLinked = true }: { id: string; sku: string; name: string; isLinked?: boolean }) {
  return (
    <VStack gap={0}>
      {isLinked ? <Link href={partAddress(id)}>{name}</Link> : <Text weight="semibold">{name}</Text>}
      <Text color="secondary">{sku}</Text>
    </VStack>
  );
}

/** The photo is for the eye only: what it shows is said by the name and the SKU beside it. */
export function PartPhoto({ photoId, size }: { photoId: string | null; size: number }) {
  const orgId = useOrgId();
  return photoId && (
    <HStack>
      <img src={thumbnailAddress(orgId, photoId)} alt="" width={size} height={size} loading="lazy" style={{ objectFit: 'cover' }} />
    </HStack>
  );
}

/** The work behind a movement or a reservation. What the server does not name stays without a name here. */
export function WorkName({ id, number }: { id: string | null; number: string | null }) {
  const account = useSignedIn();
  if (id === null || number === null) {
    return <Text>–</Text>;
  }

  return isAllowedSomewhere(account, 'ViewWorkOrders') ? <Link href={workOrderAddress(id)}>{number}</Link> : <Text>{number}</Text>;
}
