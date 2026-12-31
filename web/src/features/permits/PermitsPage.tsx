import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { PermitTable } from './PermitTable';
import { permitTypeName, PERMIT_STATES, useAllPermitTypes, usePermits } from './permits';

const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** The permits of the work that the person can see, the newest period first. */
export default function PermitsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const types = useAllPermitTypes();
  const state = oneOf(PERMIT_STATES, address.text('status'));
  const type = address.id('type');
  const { data, error } = usePermits({ search: address.search, state, type, site: address.id('site'), page: address.page });
  return (
    <Page title={t('permits.title')}>
      <Text color="secondary">{t('permits.help')}</Text>
      <ProblemBanner error={types.error} />
      <ListFrame
        address={address}
        searchLabel={t('permits.search')}
        filters={(
          <>
            <Selector
              label={t('requests.status')}
              value={state}
              placeholder={t('permits.anyState')}
              options={PERMIT_STATES.map((value) => ({ value, label: t(`permits.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <Selector
              label={t('permits.type')}
              value={type}
              placeholder={t('permits.anyType')}
              options={(types.data ?? []).map((one) => ({ value: one.id, label: permitTypeName(t, one) }))}
              onChange={(value) => address.change('type', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
          </>
        )}
        none={t('permits.none')}
        error={error}
        data={data}
      >
        <PermitTable label={t('permits.title')} permits={data?.items ?? []} />
      </ListFrame>
    </Page>
  );
}
