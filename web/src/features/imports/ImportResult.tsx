import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { useDates } from '../../shell/useDates';
import { locationAddress } from '../locations/locations';
import { OFFERS_ADDRESS } from '../purchasing/purchasing';
import { StepHeading } from './StepHeading';
import type { AppliedImport, ImportDetails } from './imports';

/** Where the new records are. */
const LISTS = {
  Locations: ({ facilityId }: ImportDetails) => locationAddress(facilityId),
  Assets: ({ facilityId }: ImportDetails) => `/assets?site=${facilityId}`,
  People: () => '/admin/invitations?status=Pending',
  Offers: () => OFFERS_ADDRESS,
};

/** What an import has done, now or earlier. */
export function ImportResult({ details, isEarlier, onStartAgain }: AppliedImport & { onStartAgain: () => void }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { kind, validCount, skippedCount, appliedAt } = details;
  return (
    <VStack gap={4}>
      <StepHeading title={t('imports.done')} />
      {isEarlier && <Text>{t('imports.earlier', { when: appliedAt ? dateTime(appliedAt) : '' })}</Text>}
      <Done text={t('imports.added', { count: validCount })} />
      {skippedCount > 0 && <Text type="supporting">{t('imports.leftAlone', { count: skippedCount })}</Text>}
      <HStack gap={4} vAlign="center" wrap="wrap">
        <Link href={LISTS[kind](details)}>{t(`imports.show${kind}`)}</Link>
        <Button label={t('imports.startAgain')} onClick={onStartAgain} />
      </HStack>
    </VStack>
  );
}
