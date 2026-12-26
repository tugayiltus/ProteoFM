import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, placeName } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { DecisionDialog } from './DecisionDialog';
import { AGES, useApprovals, type ApprovalItem } from './approvals';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTION_WIDTH = 110;

/** The requests that wait for a decision, the oldest first. */
export default function ApprovalsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.text('site');
  const category = address.text('category');
  const age = oneOf(AGES, address.text('age'));
  const { data, error } = useApprovals({ search: useDebounced(address.search), site, category, age, page: address.page });
  const { data: tree } = useLocationTree();
  const { data: categories } = useAllRequestCategories();
  const [open, setOpen] = useState<ApprovalItem | null>(null);
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ManageWorkOrders', id));
  return (
    <Page title={t('approvals.title')}>
      <ListFrame
        address={address}
        searchLabel={t('approvals.search')}
        filters={(
          <>
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map((item) => namedOption(t, item))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
            <Selector
              label={t('requests.category')}
              value={category}
              placeholder={t('approvals.anyCategory')}
              options={(categories ?? []).map(({ id, name }) => ({ value: id, label: name }))}
              onChange={(value) => address.change('category', value)}
              hasClear
              hasSearch
            />
            <Selector
              label={t('approvals.age')}
              value={age}
              placeholder={t('approvals.anyAge')}
              options={AGES.map((days) => ({ value: days, label: t('approvals.days', { count: Number(days) }) }))}
              onChange={(value) => address.change('age', value)}
              hasClear
            />
          </>
        )}
        none={t('approvals.none')}
        error={error}
        data={data}
      >
        <Table<ApprovalItem & Record<string, unknown>>
          aria-label={t('approvals.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ title, number, similar }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{title}</Text>
                  <Text type="supporting" color="secondary">{number}</Text>
                  {similar.length > 0 && <Text type="supporting">{t('approvals.similarCount', { count: similar.length })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'place', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ place }) => <Text>{placeName(place)}</Text>,
            },
            {
              key: 'categoryName', header: t('requests.category'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ categoryName, priority }) => (
                <VStack gap={0}>
                  <Text>{categoryName}</Text>
                  <Text type="supporting" color="secondary">{t(`priority.${priority}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'createdAt', header: t('requests.sentAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt, requesterName }) => (
                <VStack gap={0}>
                  <Text>{dateTime(createdAt)}</Text>
                  <Text type="supporting" color="secondary">{requesterName}</Text>
                </VStack>
              ),
            },
            {
              key: 'decide', header: t('members.actions'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: (item) => (
                <Button label={t('approvals.decideOn', { name: item.title })} onClick={() => setOpen(item)}>{t('approvals.decide')}</Button>
              ),
            },
          ]}
        />
      </ListFrame>
      {open && <DecisionDialog key={open.id} item={open} onClose={() => setOpen(null)} />}
    </Page>
  );
}
