// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ENDED_PERMIT, EVIDENCE, NOISE, onEnvironment, WASTE_WATER } from '../../../test/environment';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { LEAKING } from '../../../test/findings';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import type { Permission } from '../../api/session';

const PAGE = `/environment/obligations/${WASTE_WATER.item.id}`;
const FILE = 'environment-2026-10-01-2026-12-31.xlsx';
const DONE = `The file ${FILE} was handed to the browser.`;
const DOWNLOAD = 'Download the evidence';
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const server = (more: Record<string, Handler | Reply> = {}) => onEnvironment(new FakeApi({
  'GET /me': may('ViewWorkOrders', 'ManageWorkOrders'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET ${EVIDENCE}`]: () => new Response('sample', { headers: { 'Content-Disposition': `attachment; filename=${FILE}` } }),
}), more);
const askedOf = (api: FakeApi) => api.asked(`GET ${EVIDENCE}`).map((query) => Object.fromEntries(new URLSearchParams(query)));
const enterDay = async (user: UserEvent, label: string, text: string) => {
  const field = screen.getByRole('combobox', { name: new RegExp(`^${label}\\b`) });
  await user.clear(field);
  await user.type(field, `${text}{Enter}`);
};

beforeEach(() => {
  Object.assign(URL, { createObjectURL: () => 'blob:sample', revokeObjectURL: () => undefined });
});

test('each breach names what went wrong and leads to its one case', async () => {
  await openApp(PAGE, server());
  const breaches = within(await screen.findByRole('list', { name: 'Breaches' }));
  expect(breaches.getByText('The record was not there in time')).toBeInTheDocument();
  expect(breaches.getByText('The value is outside the limit of the organization')).toBeInTheDocument();
  expect(breaches.getByText('A document ended without a renewal')).toBeInTheDocument();
  expect(breaches.getByText(ENDED_PERMIT.name)).toBeInTheDocument();
  for (const link of breaches.getAllByRole('link', { name: 'Open the case' })) {
    expect(link).toHaveAttribute('href', `/findings/${LEAKING.item.id}`);
  }

  // The second case belongs to persons with another right.
  expect(breaches.getAllByRole('link')).toHaveLength(2);
  expect(breaches.getByText('The case is open to other persons only.')).toBeInTheDocument();
});

test('an obligation without a breach says so', async () => {
  await openApp(`/environment/obligations/${NOISE.item.id}`, server());
  expect(await screen.findByText('There are no breaches.')).toBeInTheDocument();
});

test('the evidence keeps the site of the page and the chosen days', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: DOWNLOAD }));
  expect(await screen.findAllByText('Fill in this field.')).not.toHaveLength(0);
  expect(askedOf(api)).toEqual([]);

  await enterDay(user, 'From', '2026-10-01');
  await enterDay(user, 'To', '2026-12-31');
  await user.click(screen.getByRole('button', { name: DOWNLOAD }));
  expect(await screen.findByText(DONE)).toBeInTheDocument();
  expect(askedOf(api)).toEqual([{ facilityId: SITE.id, from: '2026-10-01', to: '2026-12-31', language: 'en' }]);

  // The words about the file go away with the days that it was made for.
  await enterDay(user, 'To', '2026-12-30');
  await waitFor(() => expect(screen.queryByText(DONE)).not.toBeInTheDocument());
});

test('a day that cannot be read is not exported as the day before it', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  await screen.findByRole('button', { name: DOWNLOAD });
  await enterDay(user, 'From', '2026-10-01');
  await enterDay(user, 'To', '2026-12-31');
  const to = screen.getByRole('combobox', { name: /^To\b/ });
  await user.clear(to);
  await user.type(to, 'soon');
  await user.click(screen.getByRole('button', { name: DOWNLOAD }));
  await waitFor(() => expect(to).toBeInvalid());
  expect(askedOf(api)).toEqual([]);
});

test('the list offers the evidence of a chosen site, and says when it is too large', async () => {
  const api = server({ [`GET ${EVIDENCE}`]: () => problem(422, 'report.export_too_large') });
  const { user } = await openApp('/environment/obligations', api);
  await screen.findByRole('button', { name: DOWNLOAD });
  const evidence = screen.getAllByRole('button', { name: /^Site/ }).at(-1);
  if (!evidence) {
    throw new Error('The evidence has no choice of the site');
  }

  await user.click(evidence);
  const site = (await screen.findAllByRole('option', { name: SITE.name, hidden: true })).at(-1);
  if (!site) {
    throw new Error('The evidence does not offer the site');
  }

  await user.click(site);
  await enterDay(user, 'From', '2026-10-01');
  await enterDay(user, 'To', '2026-12-31');
  await user.click(screen.getByRole('button', { name: DOWNLOAD }));
  await waitFor(() => expect(askedOf(api)).toHaveLength(1));
  await expectAlert('This report has more than 10,000 records.');
  expect(screen.queryByText(DONE)).not.toBeInTheDocument();
});

test('whoever does not manage the work gets no evidence', async () => {
  await openApp('/environment/obligations', server({ 'GET /me': may('ViewWorkOrders') }));
  expect(await screen.findByRole('table', { name: 'Environmental obligations' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: DOWNLOAD })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'New obligation' })).not.toBeInTheDocument();
});
