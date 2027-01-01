// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CALENDARS, OFFICE_1 } from '../../../test/calendars';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { AT_SITE, EVERYWHERE, POLICIES, UNPUBLISHED_CALENDAR } from '../../../test/policies';
import { listOf, rowOf } from '../../../test/queries';
import { readDuration, writeDuration } from './policies';

const LIST = `/orgs/${NORTH.id}/sla/policies`;
const ALL = 'Whole organization';

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${LIST}`]: () => ({ items: POLICIES, total: POLICIES.length }),
  [`GET /orgs/${NORTH.id}/sla/calendars`]: () => ({ items: CALENDARS, total: CALENDARS.length }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  ...more,
});

async function choose(user: UserEvent, name: string, action: string) {
  const trigger = (await rowOf(name)).getByRole('button', { name: `Actions for ${name} 1` });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
}

test.each([
  ['', null], ['4:30', 270], [' 0:05 ', 5], ['100:00', 6000], ['0:00', undefined], ['4', undefined], ['4:60', undefined], ['-1:00', undefined],
])('the duration "%s" is read', (text, expected) => {
  expect(readDuration(text)).toBe(expected);
});

test('a duration is written the way it is read', () => {
  expect([null, 5, 270, 6000].map(writeDuration)).toEqual(['', '0:05', '4:30', '100:00']);
});

test('the list shows scope, targets, calendar and pauses of every version', async () => {
  await openApp('/admin/sla', server());
  const all = await rowOf(ALL);
  expect(all.getByText('Low: closed within 40:00')).toBeInTheDocument();
  expect(all.getByText('High: answered within 0:30, closed within 4:00')).toBeInTheDocument();
  expect(all.getByText('Office')).toBeInTheDocument();
  expect(all.getByText('Paused by: Waiting for parts, Waiting for approval')).toBeInTheDocument();
  expect((await rowOf(SITE.name)).getByText('Draft')).toBeInTheDocument();
});

test('wrong times are told before anything is sent, then the policy is added', async () => {
  const add = `POST ${LIST}`;
  const api = server({ [add]: () => AT_SITE });
  const app = await openApp('/admin/sla', api);
  await app.user.click(await screen.findByRole('button', { name: 'Add targets' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add targets' }));
  const response = dialog.getByRole('textbox', { name: 'High: first response' });
  const resolution = dialog.getByRole('textbox', { name: 'High: closing' });
  await app.user.type(response, '5:00');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(resolution).toBeInvalid());

  await app.user.type(resolution, '4:00');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(resolution).toBeInvalid());
  expect(api.sent(add)).toEqual([]);

  await app.user.clear(response);
  await app.user.type(response, '1:30');
  await app.user.click(dialog.getByRole('checkbox', { name: 'Waiting for parts' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(add)).toEqual([{
    facilityId: null, calendarSeriesId: OFFICE_1.seriesId,
    targets: [{ priority: 'High', responseMinutes: 90, resolutionMinutes: 240 }], pausingReasons: ['Parts'],
  }]));
});

test('a draft is changed with its version, and a published policy gets a new version for the same scope', async () => {
  const change = `PUT ${LIST}/${AT_SITE.id}`;
  const add = `POST ${LIST}`;
  const api = server({ [change]: () => AT_SITE, [add]: () => problem(409, 'sla_policy.draft_exists') });
  const app = await openApp('/admin/sla', api);
  await choose(app.user, SITE.name, 'Edit');
  const draft = within(await screen.findByRole('dialog', { name: `Edit ${SITE.name}` }));
  await app.user.type(draft.getByRole('textbox', { name: 'Low: closing' }), '8:00');
  await app.user.click(draft.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(change)).toEqual([{
    version: 3, calendarSeriesId: OFFICE_1.seriesId, pausingReasons: [],
    targets: [{ priority: 'Low', responseMinutes: null, resolutionMinutes: 480 }, ...AT_SITE.targets],
  }]));

  await choose(app.user, ALL, 'New version');
  const next = within(await screen.findByRole('dialog', { name: `New version of ${ALL}` }));
  await app.user.click(next.getByRole('button', { name: 'Save' }));
  await expectAlert('There is already a draft for this scope.');
  expect(api.sent(add)).toEqual([{
    facilityId: null, calendarSeriesId: OFFICE_1.seriesId, targets: EVERYWHERE.targets, pausingReasons: EVERYWHERE.pausingReasons,
  }]);
});

test('a draft is published only after a question', async () => {
  const publish = `POST ${LIST}/${AT_SITE.id}/publish`;
  const api = server({ [publish]: () => AT_SITE });
  const app = await openApp('/admin/sla', api);
  await choose(app.user, SITE.name, 'Publish');
  const question = within(await screen.findByRole('alertdialog', { name: `Publish ${SITE.name}?` }));
  expect(api.sent(publish)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(api.sent(publish)).toEqual([{ version: 3 }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
});

test('a draft is deleted with its version', async () => {
  const remove = `DELETE ${LIST}/${AT_SITE.id}`;
  const api = server({ [remove]: () => new Response(null, { status: 204 }) });
  const app = await openApp('/admin/sla', api);
  await choose(app.user, SITE.name, 'Delete');
  const question = within(await screen.findByRole('alertdialog', { name: `Delete the draft of ${SITE.name}?` }));
  await app.user.click(question.getByRole('button', { name: 'Delete' }));
  await waitFor(() => expect(api.asked(remove)).toEqual(['version=3']));
});

test('without published working hours nothing can be added', async () => {
  await openApp('/admin/sla', server({
    [`GET ${LIST}`]: () => ({ items: [], total: 0 }),
    [`GET /orgs/${NORTH.id}/sla/calendars`]: () => ({ items: [UNPUBLISHED_CALENDAR], total: 1 }),
  }));
  expect(await screen.findByText('Publish working hours first.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Add targets' })).toHaveAttribute('aria-disabled', 'true');
});
