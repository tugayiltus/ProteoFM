import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { PLANS_ADDRESS } from '../maintenance/maintenance';
import { SiteFilter } from '../reports/SiteFilter';
import { ChoiceFilter } from './ChoiceFilter';
import { ConfidenceBadge } from './ConfidenceBadge';
import { ProposalBadge } from './ProposalBadge';
import { PROPOSAL_STATES, proposalAddress, useProposals, type Proposal } from './proposals';
import { useIntervalText } from './useIntervalText';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const CELL_WIDTH = 140;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 160;
const PLAN_RIGHTS = ['ManageWorkOrders'] as const;

/** The proposed intervals, the open ones and those that a person decided. */
export default function ProposalsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const intervalText = useIntervalText();
  const address = useAddressFilter();
  const asset = address.id('asset');
  const plan = address.id('plan');
  const { data, error } = useProposals({
    site: address.id('site'), asset, plan, state: oneOf(PROPOSAL_STATES, address.text('state')), page: address.page,
  });
  return (
    <Page title={t('intervals.title')} actions={<Link href={PLANS_ADDRESS}>{t('maintenance.plans')}</Link>}>
      <Text color="secondary">{`${t('intervals.help')} ${t('intervals.howTo')}`}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={PLAN_RIGHTS} />
            <ChoiceFilter
              address={address}
              name="state"
              label={t('locations.state')}
              any={t('intervals.anyState')}
              all={PROPOSAL_STATES}
              nameOf={(state) => t(`intervals.state${state}`)}
            />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
            {plan && <Button label={t('intervals.allPlans')} onClick={() => address.change('plan', null)} />}
          </>
        )}
        none={t('intervals.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Proposal & Record<string, unknown>>
          aria-label={t('intervals.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'asset', header: t('assets.asset'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, asset: item, present, proposed }) => (
                <VStack gap={0}>
                  <Link href={proposalAddress(id)}>{sampleName(t, item)}</Link>
                  <Text type="supporting" color="secondary">
                    {t('intervals.fromTo', { present: intervalText(present), proposed: intervalText(proposed) })}
                  </Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: ({ state }) => <ProposalBadge state={state} />,
            },
            {
              key: 'confidence', header: t('risks.confidence'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ confidence }) => <ConfidenceBadge confidence={confidence} />,
            },
            {
              key: 'createdAt', header: t('intervals.createdAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt }) => dateTime(createdAt),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
