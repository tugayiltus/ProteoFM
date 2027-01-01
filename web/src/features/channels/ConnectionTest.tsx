import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { INTEGRATIONS_ADDRESS } from '../integrations/integrations';
import { useConnectionTest, type ConnectionState } from './channels';

/** What a person has to repair is a warning. The words say the same, because a colour alone says nothing. */
const STATUS: Readonly<Record<ConnectionState, 'info' | 'warning' | 'success'>> = {
  ByHand: 'info', OutOfUse: 'info', NoConnection: 'warning', MissingScope: 'warning', MissingSite: 'warning', NoSample: 'warning',
  Silent: 'warning', Working: 'success',
};
/** These states are repaired at the connection, which only some people may open. */
const AT_THE_CONNECTION: readonly ConnectionState[] = ['NoConnection', 'MissingScope', 'MissingSite'];

/** Tests the way from the source to this channel. The test only reads. */
export function ConnectionTest({ id }: { id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const { data, error, isFetching, refetch } = useConnectionTest(id);
  return (
    <VStack gap={3}>
      <HStack gap={3} justify="between" wrap="wrap">
        <Heading level={2}>{t('channels.connection')}</Heading>
        <Button label={t('channels.test')} isLoading={isFetching} onClick={() => void refetch()} />
      </HStack>
      <Text>{t('channels.onlyReads')}</Text>
      <ProblemBanner error={error} />
      {data && !error && (
        <>
          <Banner
            status={STATUS[data.state]}
            title={t(`channels.states.${data.state}`)}
            description={t(`channels.nextSteps.${data.state}`)}
          />
          {data.lastSampleAt && <Text>{t('channels.lastMeasured', { time: dateTime(data.lastSampleAt) })}</Text>}
          {data.lastReceivedAt && <Text>{t('channels.lastReceived', { time: dateTime(data.lastReceivedAt) })}</Text>}
          {AT_THE_CONNECTION.includes(data.state) && isAllowed(account, 'ManageIntegrations') && (
            <Link href={INTEGRATIONS_ADDRESS}>{t('channels.openConnections')}</Link>
          )}
        </>
      )}
    </VStack>
  );
}
