import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { CostTabs } from './CostTabs';
import { LedgerTable } from './LedgerTable';
import { LEDGER_ADDRESS, LEDGER_STATES, useLedgerLines, useRepeatLine } from './ledger';

/** What became of the costs that were sent to a ledger outside. One refused line is sent again without the others. */
export default function LedgerPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const state = oneOf(LEDGER_STATES, address.text('state'));
  const workOrderId = address.id('work');
  const { data, error } = useLedgerLines({ workOrderId, state, facilityId: address.id('site') }, address.page);
  const repeat = useMutation({ mutationFn: useRepeatLine() });
  // The button goes away with the state that it was for.
  useFocusAfter(repeat.isPending);
  return (
    <Page title={t('ledger.title')}>
      <CostTabs />
      <Text color="secondary">{t('ledger.help')}</Text>
      {workOrderId && (
        <HStack gap={2} wrap="wrap">
          <Text>{t('ledger.oneWork')}</Text>
          <Link href={LEDGER_ADDRESS}>{t('purchases.showAll')}</Link>
        </HStack>
      )}
      <ProblemBanner error={repeat.error} />
      {repeat.isSuccess && <Done text={t('ledger.repeated')} />}
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewStockCosts']} />
            <Selector
              label={t('locations.state')}
              value={state}
              placeholder={t('members.anyState')}
              options={LEDGER_STATES.map((value) => ({ value, label: t(`ledger.states.${value}`) }))}
              onChange={(value) => address.change('state', value)}
              hasClear
            />
          </>
        )}
        none={t('ledger.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <LedgerTable lines={data?.items ?? []} sending={repeat.isPending ? repeat.variables.id : null} onRepeat={(line) => repeat.mutate(line)} />
      </ListFrame>
    </Page>
  );
}
