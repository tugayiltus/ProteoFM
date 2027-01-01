import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { EvidenceOfSites } from './EvidenceExport';
import { ObligationTable } from './ObligationTable';
import { MEDIA, OBLIGATIONS_ADDRESS, useObligations } from './environment';

const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** What the sites have to record for waste, water, air and noise, and what is missing. */
export default function ObligationsPage() {
  const { t } = useTranslation();
  const canManage = isAllowedSomewhere(useSignedIn(), 'ManageWorkOrders');
  const address = useAddressFilter();
  const medium = oneOf(MEDIA, address.text('medium'));
  const hasMissing = address.text('missing') === 'yes';
  const { data, error } = useObligations({ medium, site: address.id('site'), hasMissing, page: address.page });
  return (
    <Page title={t('environment.title')} actions={canManage && <Button label={t('environment.new')} variant="primary" href={`${OBLIGATIONS_ADDRESS}/new`} />}>
      <Text color="secondary">{t('environment.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('environment.medium')}
              value={medium}
              placeholder={t('environment.anyMedium')}
              options={MEDIA.map((value) => ({ value, label: t(`environment.mediums.${value}`) }))}
              onChange={(value) => address.change('medium', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
            <CheckboxInput
              label={t('environment.onlyMissing')}
              value={hasMissing}
              onChange={(value) => address.change('missing', value ? 'yes' : null)}
            />
          </>
        )}
        none={t('environment.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <ObligationTable obligations={data?.items ?? []} />
      </ListFrame>
      {canManage && <EvidenceOfSites />}
    </Page>
  );
}
