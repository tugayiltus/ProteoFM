import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, placeName } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useLocationTree } from '../locations/locations';
import { useAllDepartments } from '../requestCatalog/catalog';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { DecisionDialog } from './DecisionDialog';
import { StepDialog } from './StepDialog';
import { AGES, mayActOn, openStepOf, requesterOf, useApprovals, type ApprovalItem } from './approvals';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTION_WIDTH = 140;

const DAY = 24 * 60 * 60 * 1000;

const [ALL, MINE] = ['all', 'mine'];

/** For whom the request waits now, and since when it is late. */
function Waits({ item, readAt }: { item: ApprovalItem; readAt: number }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const step = openStepOf(item);
  if (!step) {
    return <Text>{t('approvals.lastDecision')}</Text>;
  }

  const { approverName, dueAt } = step;
  return (
    <VStack gap={0}>
      <Text>{t('approvals.step', { position: item.steps.findIndex(({ id }) => id === step.id) + 1, total: item.steps.length, name: approverName })}</Text>
      {dueAt && (
        <Text type="supporting" color="secondary">
          {t(Date.parse(dueAt) < readAt ? 'approvals.overdue' : 'approvals.dueAt', { time: dateTime(dueAt) })}
        </Text>
      )}
    </VStack>
  );
}

/** The requests that wait for a decision, the oldest first. */
export default function ApprovalsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.text('site');
  const category = address.text('category');
  const department = address.text('department');
  const isMine = address.text('show') === MINE;
  const age = oneOf(AGES, address.text('age'));
  const { data, error, dataUpdatedAt, refetch } = useApprovals({ search: useDebounced(address.search), site, category, department, isMine, age, page: address.page });
  const { data: tree, error: treeError } = useLocationTree();
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const { data: departments, error: departmentsError } = useAllDepartments();
  const [open, setOpen] = useState<ApprovalItem | null>(null);
  const [decided, setDecided] = useState<string | null>(null);
  /** The request whose dialog has closed because it does not wait here any more. */
  const [lapsed, setLapsed] = useState<string | null>(null);
  const step = open && openStepOf(open);
  // The row of a decided request is gone, and its button with it.
  useFocusAfter(open !== null);
  const dialog = open && {
    item: open,
    onDone: () => {
      setDecided(open.title);
      setOpen(null);
    },
    onReload: () => void refetch().then(({ data: found }) => {
      const present = found?.items.find(({ id }) => id === open.id) ?? null;
      setLapsed(present ? null : open.title);
      setOpen(present);
    }),
    onClose: () => setOpen(null),
  };
  const choose = (item: ApprovalItem) => {
    setDecided(null);
    setLapsed(null);
    setOpen(item);
  };
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ManageWorkOrders', id));
  return (
    <Page title={t('approvals.title')}>
      {decided && <Done text={t('approvals.saved', { name: decided })} />}
      {lapsed && <Banner role="status" status="info" container="card" title={t('approvals.lapsed', { name: lapsed })} />}
      <ProblemBanner error={treeError ?? categoriesError ?? departmentsError} />
      <ListFrame
        address={address}
        searchLabel={t('approvals.search')}
        filters={(
          <>
            <Selector
              label={t('approvals.waiting')}
              value={isMine ? MINE : ALL}
              options={[{ value: ALL, label: t('approvals.allWaiting') }, { value: MINE, label: t('approvals.waitingForMe') }]}
              onChange={(value) => address.change('show', value === MINE ? MINE : null)}
            />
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
              label={t('requestRouting.requesterDepartment')}
              value={department}
              placeholder={t('approvals.anyDepartment')}
              options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
              onChange={(value) => address.change('department', value)}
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
        <RecordTable<ApprovalItem & Record<string, unknown>>
          aria-label={t('approvals.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ title, number, similar, form }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{title}</Text>
                  <Text type="supporting" color="secondary">{number}</Text>
                  {form && <Text type="supporting" color="secondary">{form.title}</Text>}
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
              renderCell: ({ createdAt, ...item }) => {
                const days = Math.floor((dataUpdatedAt - Date.parse(createdAt)) / DAY);
                return (
                  <VStack gap={0}>
                    <Text>{dateTime(createdAt)}</Text>
                    {days > 0 && <Text type="supporting">{t('approvals.waitsSince', { count: days })}</Text>}
                    <Text type="supporting" color="secondary">{requesterOf(t, item)}</Text>
                  </VStack>
                );
              },
            },
            {
              key: 'steps', header: t('approvals.steps'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: (item) => <Waits item={item} readAt={dataUpdatedAt} />,
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: (item) => {
                const waiting = openStepOf(item);
                const canAct = !waiting || mayActOn(waiting, dataUpdatedAt);
                return (
                  <Button label={t(canAct ? 'approvals.decideOn' : 'approvals.showOn', { name: item.title })} onClick={() => choose(item)}>
                    {t(canAct ? 'approvals.decide' : 'approvals.show')}
                  </Button>
                );
              },
            },
          ]}
        />
      </ListFrame>
      {dialog && step && <StepDialog key={step.id} {...dialog} step={step} readAt={dataUpdatedAt} />}
      {dialog && !step && <DecisionDialog key={dialog.item.id} {...dialog} />}
    </Page>
  );
}
