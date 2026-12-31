import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, useAsset, useCategory } from '../assets/assets';
import { CategoryPicker } from '../assets/CategoryPicker';
import { AssetChoice } from '../procedures/AssetChoice';
import { SiteFilter } from '../reports/SiteFilter';
import { useAmounts } from '../reports/useAmounts';
import { useAnalyses, type Analysis } from './analyses';
import { AnalysisDialog } from './AnalysisDialog';
import { AnalysisHistoryDialog } from './AnalysisHistoryDialog';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 200;
const RATING_WIDTH = 160;
const ACTIONS_WIDTH = 90;
const VIEW_RIGHTS = ['ViewAssets'] as const;

type Open = { what: 'add' } | { what: 'change' | 'history'; item: Analysis } | null;

const targetOf = (t: TFunction, { asset, categoryName }: Analysis) => (
  asset ? sampleName(t, asset) : t('analyses.wholeCategory', { name: categoryName ?? '–' })
);

/** What a person can do with one analysis. The list does not name the site of an asset, so a person for single sites asks for it. */
function Actions({ item, onOpen }: { item: Analysis; onOpen: (open: Open) => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const isForAll = isAllowed(account, 'ManageAssets');
  const needsSite = !isForAll && isAllowedSomewhere(account, 'ManageAssets');
  const { data: asset } = useAsset(needsSite && item.asset ? item.asset.id : null);
  const canChange = !item.asset?.isSample && (isForAll || (asset !== undefined && isAllowedIn(account, 'ManageAssets', asset.facilityId)));
  return (
    <MoreMenu
      label={t('people.actionsFor', { name: `${item.failureMode}, ${targetOf(t, item)}` })}
      items={[
        ...(canChange ? [{ label: t('departments.edit'), onClick: () => onOpen({ what: 'change', item }) }] : []),
        { label: t('analyses.history'), onClick: () => onOpen({ what: 'history', item }) },
      ]}
    />
  );
}

/** How assets can fail, what follows and what is done about it, the most pressing entries first. */
export default function AnalysesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { count } = useAmounts();
  const address = useAddressFilter();
  const [asset, category] = [address.id('asset'), address.id('category')];
  const { data: chosenCategory } = useCategory(category);
  const { data, error } = useAnalyses({ site: address.id('site'), asset, category, state: address.state, page: address.page });
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  return (
    <Page
      title={t('analyses.title')}
      actions={isAllowedSomewhere(account, 'ManageAssets') && (
        <Button variant="primary" label={t('analyses.add')} onClick={() => setOpen({ what: 'add' })} />
      )}
    >
      <Text color="secondary">{t('analyses.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={VIEW_RIGHTS} />
            <AssetChoice value={asset} onChange={(id) => address.change('asset', id)} placeholder={t('assets.asset')} />
            <CategoryPicker value={category ? chosenCategory ?? null : null} onChange={(entry) => address.change('category', entry?.id ?? null)} isFilter />
          </>
        )}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('analyses.none')}
        error={error}
        data={data}
      >
        <Table<Analysis & Record<string, unknown>>
          aria-label={t('analyses.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'failureMode', header: t('failureModes.mode'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (
                <VStack gap={1}>
                  <Text weight="semibold">{item.failureMode}</Text>
                  {item.asset ? <Link href={assetAddress(item.asset.id)}>{targetOf(t, item)}</Link> : <Text>{targetOf(t, item)}</Text>}
                  {!item.isActive && <HStack><Badge label={t('departments.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'effect', header: t('analyses.effect'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ rating }) => (
                <VStack gap={0}>
                  <Text>{rating.effect}</Text>
                  <Text type="supporting" color="secondary">{`${t('analyses.cause')}: ${rating.cause}`}</Text>
                </VStack>
              ),
            },
            {
              key: 'control', header: t('analyses.control'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ rating }) => rating.control ?? <Text color="secondary">{t('analyses.noControl')}</Text>,
            },
            {
              key: 'productOfRatings', header: t('analyses.product'), width: proportional(1, { minWidth: RATING_WIDTH }),
              renderCell: ({ productOfRatings, rating: { severity, occurrence, detection } }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{count(productOfRatings)}</Text>
                  <Text type="supporting" color="secondary">{t('analyses.ratings', { severity, occurrence, detection })}</Text>
                </VStack>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => <Actions item={item} onOpen={setOpen} />,
            },
          ]}
        />
      </ListFrame>
      {open?.what === 'add' && <AnalysisDialog analysis={null} onClose={close} />}
      {open?.what === 'change' && <AnalysisDialog analysis={open.item} targetName={targetOf(t, open.item)} onClose={close} />}
      {open?.what === 'history' && <AnalysisHistoryDialog analysis={open.item} targetName={targetOf(t, open.item)} onClose={close} />}
    </Page>
  );
}
