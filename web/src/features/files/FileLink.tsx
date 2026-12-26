import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { contentAddress } from './files';

/** The name of a file. It opens the file only after the check; before that it says what holds the file back. */
export function FileLink({ file: { id, name, scanState } }: { file: Pick<components['schemas']['FileItem'], 'id' | 'name' | 'scanState'> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  return scanState === 'Clean' ? <Link href={contentAddress(orgId, id)}>{name}</Link> : (
    <VStack>
      <Text>{name}</Text>
      <Text type="supporting" color="secondary">{t(`files.state.${scanState}`)}</Text>
    </VStack>
  );
}
