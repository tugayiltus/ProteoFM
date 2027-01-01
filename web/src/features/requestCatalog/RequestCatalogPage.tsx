import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { isAllowed } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, placeName } from '../assets/assets';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { CategorySelector } from './CategorySelector';
import { CategoryTree } from './CategoryTree';
import { ServiceDialog } from './ServiceDialog';
import { draftAddress, serviceAddress, useServices, type ServiceItem } from './catalog';
import { inTreeOrder } from './tree';

const TABS = ['services', 'categories'] as const;
/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const CELL_WIDTH = 150;
/** Wide enough for the longest state in each language. */
const STATE_WIDTH = 210;

function Services() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const category = address.id('category');
  const { data, error } = useServices({ ...address, search: useDebounced(address.search), category });
  const { data: categories } = useAllRequestCategories();
  const names = new Map(inTreeOrder(categories ?? []).map((one) => [one.category.id, placeName([...one.path, one.category.name])]));
  return (
    <ListFrame
      address={address}
      searchLabel={t('requestCatalog.search')}
      filters={(
        <CategorySelector
          label={t('requestCatalog.category')}
          placeholder={t('approvals.anyCategory')}
          value={category}
          onChange={(id) => address.change('category', id)}
        />
      )}
      state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('requestCatalog.inUse'), inactive: t('requestCatalog.archived') } }}
      none={t('requestCatalog.none')}
      error={error}
      data={data}
    >
      <RecordTable<ServiceItem & Record<string, unknown>>
        aria-label={t('requestCatalog.services')}
        idKey="id"
        data={data?.items ?? []}
        columns={[
          {
            key: 'title', header: t('requestCatalog.service'), width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ id, title, description }) => (
              <VStack gap={0}>
                <Link href={serviceAddress(id)}>{title}</Link>
                {description && <Text type="supporting" color="secondary" maxLines={2}>{description}</Text>}
              </VStack>
            ),
          },
          {
            key: 'categoryId', header: t('requestCatalog.category'), width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ categoryId }) => <Text>{names.get(categoryId) ?? ''}</Text>,
          },
          {
            key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: STATE_WIDTH }),
            renderCell: (item) => <HStack><ServiceState service={item} /></HStack>,
          },
          {
            key: 'scope', header: t('requestCatalog.facilities'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ facilityIds }) => (
              <Text>{facilityIds.length > 0 ? t('requestCatalog.facilityCount', { count: facilityIds.length }) : t('requestCatalog.everyFacility')}</Text>
            ),
          },
        ]}
      />
    </ListFrame>
  );
}

/** Whether people can choose the service: archived, never published, or open with its version. */
export function ServiceState({ service: { isActive, publishedNumber } }: { service: ServiceItem }) {
  const { t } = useTranslation();
  if (!isActive) {
    return <Badge variant="neutral" label={t('requestCatalog.archived')} />;
  }

  return publishedNumber === null
    ? <Badge variant="warning" label={t('requestCatalog.onlyDraft')} />
    : <Badge variant="success" label={t('requestCatalog.open', { number: publishedNumber })} />;
}

/** The services that people choose for a request, and the tree of categories that they stand in. */
export default function RequestCatalogPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const tab = oneOf(TABS, address.text('tab')) ?? 'services';
  const [isAdding, setIsAdding] = useState(false);
  const panelId = useId();
  const canManage = isAllowed(useSignedIn(), 'ManageCategories');
  return (
    <Page
      title={t('requestCatalog.title')}
      actions={canManage && <Button label={t('requestCatalog.add')} variant="primary" onClick={() => setIsAdding(true)} />}
    >
      <Text color="secondary">{t('requestCatalog.help')}</Text>
      <TabList role="tablist" aria-label={t('requestCatalog.title')} value={tab} onChange={(value) => address.changeAll({ tab: value, search: null })} hasDivider>
        {TABS.map((value) => <Tab key={value} value={value} label={t(`requestCatalog.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`requestCatalog.${tab}`)}>
        {tab === 'services' ? <Services /> : <CategoryTree canManage={canManage} />}
      </VStack>
      {isAdding && <ServiceDialog service={null} onSaved={({ id }) => void navigate(draftAddress(id))} onClose={() => setIsAdding(false)} />}
    </Page>
  );
}
