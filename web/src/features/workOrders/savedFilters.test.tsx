// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { PUMP_CHECK, workItem } from '../../../test/workOrders';
import type { SavedFilterItem } from './keptFilters';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/work-orders`;
const FILTERS = `${ORG}/saved-filters`;
const URGENT: SavedFilterItem = {
  id: '0199b3a0-0000-7000-8000-00000000f101', name: 'Urgent here', version: 2,
  filter: { priority: 'High', facilityId: SITE.id, unassigned: true, measure: 'Overdue', from: '2027-01-04', to: '2027-01-10', search: 'pump' },
};
const OPENED = `/work-orders?saved=${URGENT.id}&search=pump&show=Unassigned&priority=High&site=${SITE.id}&measure=Overdue&from=2027-01-04&to=2027-01-10`;

/** A server that keeps the filters. */
function work(first: SavedFilterItem[] = [], more: Record<string, Handler | Reply> = {}) {
  let kept = first;
  const server = new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    [LIST]: () => ({ items: [workItem(PUMP_CHECK)], total: 1 }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${FILTERS}`]: () => ({ items: kept, total: kept.length }),
    [`POST ${FILTERS}`]: (body) => {
      const created = { ...body as Pick<SavedFilterItem, 'name' | 'filter'>, id: URGENT.id, version: 1 };
      kept = [...kept, created];
      return Response.json(created, { status: 201 });
    },
    [`PUT ${FILTERS}/${URGENT.id}`]: (body) => {
      const { name, filter, version } = body as SavedFilterItem;
      const changed = { id: URGENT.id, name, filter, version: version + 1 };
      kept = [changed];
      return changed;
    },
    [`DELETE ${FILTERS}/${URGENT.id}`]: () => {
      kept = [];
      return undefined;
    },
    ...more,
  });
  return server;
}

const choice = () => screen.findByRole('button', { name: /^Saved filter/ });

test('a saved filter opens the list with exactly what it keeps', async () => {
  const server = work([URGENT]);
  const { user, address } = await openApp('/work-orders?status=Open', server);
  await rowOf(PUMP_CHECK.title);
  const selector = await choice();
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: URGENT.name, hidden: true }));
  await waitFor(() => expect(address()).toBe(OPENED));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(LIST).at(-1)))).toEqual({
    search: 'pump', unassigned: 'true', priority: 'High', facilityId: SITE.id, measure: 'Overdue', from: '2027-01-04', to: '2027-01-10',
    page: '1', pageSize: '25',
  }));
  expect(screen.getByRole('searchbox', { name: /Search/ })).toHaveValue('pump');
});

test('the filters of the page are kept under a name, and the page then shows that name', async () => {
  const server = work();
  const { user, address } = await openApp(`/work-orders?priority=High&site=${SITE.id}&show=MyTeams`, server);
  await rowOf(PUMP_CHECK.title);
  await user.click(await screen.findByRole('button', { name: 'Save this filter' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Save this filter' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name of the filter/ }), ' My urgent work ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(`/work-orders?priority=High&site=${SITE.id}&show=MyTeams&saved=${URGENT.id}`));
  expect(server.sent(`POST ${FILTERS}`)).toEqual([
    { name: 'My urgent work', filter: { group: 'MyTeams', priority: 'High', facilityId: SITE.id } },
  ]);
  // The address changes a moment before the choice does.
  await waitFor(async () => expect(await choice()).toHaveTextContent('My urgent work'));
});

test('without a filter there is nothing to save, and days of a target are named as not saved', async () => {
  const { unmount } = await openApp('/work-orders?dueFrom=2027-01-04', work());
  await rowOf(PUMP_CHECK.title);
  expect(screen.queryByRole('button', { name: 'Save this filter' })).not.toBeInTheDocument();
  unmount();
  await openApp('/work-orders?dueFrom=2027-01-04&priority=High', work());
  expect(await screen.findByText('The days “Due from” and “Due until” are not saved with the filter.')).toBeInTheDocument();
});

test('a name that is taken keeps the dialog open and says why', async () => {
  const server = work([], { [`POST ${FILTERS}`]: () => problem(409, 'saved_filter.name_taken') });
  const { user } = await openApp('/work-orders?priority=High', server);
  await user.click(await screen.findByRole('button', { name: 'Save this filter' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Save this filter' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name of the filter/ }), 'Urgent here');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('You already have a filter with this name.');
  expect(dialog.getByRole('textbox', { name: /^Name of the filter/ })).toHaveValue('Urgent here');
});

test('another choice can be saved in the opened filter', async () => {
  const server = work([URGENT]);
  const { user } = await openApp(OPENED.replace('priority=High', 'priority=Low'), server);
  await user.click(await screen.findByRole('button', { name: 'Save the changes in Urgent here' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Save the changes in Urgent here' })).not.toBeInTheDocument());
  expect(server.sent(`PUT ${FILTERS}/${URGENT.id}`)).toEqual([
    { version: 2, name: URGENT.name, filter: { ...URGENT.filter, priority: 'Low' } },
  ]);
});

test('a new name leaves what the filter keeps as it is', async () => {
  const server = work([URGENT]);
  const { user } = await openApp(OPENED.replace('priority=High', 'priority=Low'), server);
  await user.click(await screen.findByRole('button', { name: 'Rename the filter' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Rename the filter' }));
  const name = dialog.getByRole('textbox', { name: /^Name of the filter/ });
  await user.clear(name);
  await user.type(name, 'Late here');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(async () => expect(await choice()).toHaveTextContent('Late here'));
  expect(server.sent(`PUT ${FILTERS}/${URGENT.id}`)).toEqual([{ version: 2, name: 'Late here', filter: URGENT.filter }]);
});

test('a filter is deleted after a question, and the list stays as it is', async () => {
  const server = work([URGENT]);
  const { user, address } = await openApp(OPENED, server);
  await user.click(await screen.findByRole('button', { name: 'Delete the filter' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Delete the filter' }));
  await user.click(question.getByRole('button', { name: 'Delete the filter' }));
  await waitFor(() => expect(address()).toBe(OPENED.replace(`saved=${URGENT.id}&`, '')));
  expect(server.asked(`DELETE ${FILTERS}/${URGENT.id}`)).toEqual(['version=2']);
  expect(screen.queryByRole('button', { name: 'Rename the filter' })).not.toBeInTheDocument();
});

test('the focus goes to the choice of filters when the buttons of a deleted one are gone', async () => {
  let letGo = () => {};
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  let kept = [URGENT];
  const { user } = await openApp(OPENED, work([], {
    [`GET ${FILTERS}`]: () => ({ items: kept, total: kept.length }),
    [`DELETE ${FILTERS}/${URGENT.id}`]: async () => {
      await gate;
      kept = [];
      return undefined;
    },
  }));
  await user.click(await screen.findByRole('button', { name: 'Delete the filter' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Delete the filter' }));
  await user.click(question.getByRole('button', { name: 'Delete the filter' }));
  expect(await choice()).not.toHaveFocus();
  letGo();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Delete the filter' })).not.toBeInTheDocument());
  await waitFor(async () => expect(await choice()).toHaveFocus());
});
