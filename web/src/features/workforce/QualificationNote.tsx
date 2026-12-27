import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDay } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { contentAddress } from '../files/files';
import type { QualificationItem } from './workforce';

/** Days are texts such as `2027-01-31`, so their order is the order of the calendar. */
const stateOn = (today: string, { validFrom, validUntil }: QualificationItem) => {
  if (validUntil !== null && validUntil < today) {
    return 'ended';
  }

  return today < validFrom ? 'later' : 'valid';
};

/** From when to when a qualification counts, whether it counts today, and its document. */
export function QualificationNote({ item, today }: { item: QualificationItem; today: string }) {
  const { t } = useTranslation();
  const day = useDay();
  const orgId = useOrgId();
  const { validFrom, validUntil, fileId, fileName } = item;
  const state = stateOn(today, item);
  return (
    <VStack gap={1}>
      <Text color="secondary">
        {validUntil === null
          ? t('workforce.fromOn', { from: day(validFrom) })
          : t('workforce.fromTo', { from: day(validFrom), to: day(validUntil) })}
      </Text>
      {state !== 'valid' && <HStack><Badge variant={state === 'ended' ? 'warning' : 'neutral'} label={t(`workforce.qualificationState.${state}`)} /></HStack>}
      {fileId ? <Link href={contentAddress(orgId, fileId)}>{fileName ?? t('workforce.document')}</Link> : (
        <Text color="secondary">{t('workforce.noDocument')}</Text>
      )}
    </VStack>
  );
}
