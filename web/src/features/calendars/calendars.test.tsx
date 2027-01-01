// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CALENDARS, NIGHT, OFFICE_1 } from '../../../test/calendars';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { readDays, readHours } from './calendars';

const LIST = `/orgs/${NORTH.id}/sla/calendars`;

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${LIST}`]: () => ({ items: CALENDARS, total: CALENDARS.length }),
  ...more,
});

async function choose(user: UserEvent, name: string, action: string) {
  const trigger = (await rowOf(name)).getByRole('button', { name: `Actions for ${name} 1` });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
}

test.each([
  ['', []],
  ['08:00-12:00, 13:00 – 24:00', [[480, 720], [780, 1440]]],
  ['13:00-17:00,8:00-12:00', [[480, 720], [780, 1020]]],
  ['08:00-12:00, 11:59-13:00', null],
  ['12:00-12:00', null],
  ['08:00-24:01', null],
  ['08:60-09:00', null],
  ['8-12', null],
  ['08:00-12:00,', null],
])('the hours "%s" are read', (text, expected) => {
  expect(readHours(text, 'Monday')?.map((row) => [row.fromMinute, row.toMinute]) ?? null).toEqual(expected);
});

test.each([
  [' 2026-12-25\n\n2027-01-01 ', ['2026-12-25', '2027-01-01']],
  ['2026-02-30', null],
  ['25.12.2026', null],
])('the days %j are read', (text, expected) => {
  expect(readDays(text)).toEqual(expected);
});

test('the list shows hours, zone and state of every version', async () => {
  await openApp('/admin/calendars', server());
  const office = await rowOf('Office');
  expect(office.getByText('Monday: 08:00-12:00, 13:00-17:00')).toBeInTheDocument();
  expect(office.getByText('1 day without work')).toBeInTheDocument();
  expect((await rowOf('Night shift')).getByText('Sunday: 22:00-24:00')).toBeInTheDocument();
  expect((await rowOf('Night shift')).getByText('Draft')).toBeInTheDocument();
});

test('a wrong day is told before anything is sent, then the calendar is added', async () => {
  const add = `POST ${LIST}`;
  const api = server({ [add]: () => NIGHT });
  const app = await openApp('/admin/calendars', api);
  await app.user.click(await screen.findByRole('button', { name: 'Add a calendar' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a calendar' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' Office ');
  await app.user.clear(dialog.getByRole('textbox', { name: 'Tuesday' }));
  await app.user.click(dialog.getByRole('button', { name: 'Copy Monday to the days until Friday' }));
  expect(dialog.getByRole('textbox', { name: 'Sunday' })).toHaveValue('');
  for (const day of ['Tuesday', 'Wednesday', 'Thursday', 'Friday']) {
    expect(dialog.getByRole('textbox', { name: day })).toHaveValue('08:00-17:00');
    await app.user.clear(dialog.getByRole('textbox', { name: day }));
  }

  const saturday = dialog.getByRole('textbox', { name: 'Saturday' });
  await app.user.type(saturday, '9 to 5');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(saturday).toBeInvalid());
  expect(api.sent(add)).toEqual([]);

  await app.user.clear(saturday);
  await app.user.type(dialog.getByRole('textbox', { name: /Days without work/ }), '2026-12-25');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(add)).toEqual([{
    seriesId: null, name: 'Office', timeZone: 'Europe/Istanbul', hours: [{ day: 'Monday', fromMinute: 480, toMinute: 1020 }], holidays: ['2026-12-25'],
  }]));
});

test('a draft is changed with its version, and a published calendar gets a new version', async () => {
  const change = `PUT ${LIST}/${NIGHT.id}`;
  const add = `POST ${LIST}`;
  const api = server({ [change]: () => NIGHT, [add]: () => problem(409, 'calendar.draft_exists') });
  const app = await openApp('/admin/calendars', api);
  await choose(app.user, 'Night shift', 'Edit');
  const draft = within(await screen.findByRole('dialog', { name: 'Edit Night shift' }));
  await app.user.type(draft.getByRole('textbox', { name: /Name/ }), ' 2');
  await app.user.click(draft.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(change)).toEqual([
    { version: 3, name: 'Night shift 2', timeZone: 'Europe/Istanbul', hours: NIGHT.hours, holidays: [] },
  ]));

  await choose(app.user, 'Office', 'New version');
  const next = within(await screen.findByRole('dialog', { name: 'New version of Office' }));
  await app.user.click(next.getByRole('button', { name: 'Save' }));
  await expectAlert('This calendar already has a draft.');
  expect(api.sent(add)).toMatchObject([{ seriesId: OFFICE_1.seriesId, hours: OFFICE_1.hours, holidays: OFFICE_1.holidays }]);
});

test('a draft is published only after a question', async () => {
  const publish = `POST ${LIST}/${NIGHT.id}/publish`;
  const api = server({ [publish]: () => NIGHT });
  const app = await openApp('/admin/calendars', api);
  await choose(app.user, 'Night shift', 'Publish');
  const question = within(await screen.findByRole('alertdialog', { name: 'Publish Night shift?' }));
  expect(api.sent(publish)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(api.sent(publish)).toEqual([{ version: 3 }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
});

test('a draft is deleted with its version', async () => {
  const remove = `DELETE ${LIST}/${NIGHT.id}`;
  const api = server({ [remove]: () => new Response(null, { status: 204 }) });
  const app = await openApp('/admin/calendars', api);
  await choose(app.user, 'Night shift', 'Delete');
  const question = within(await screen.findByRole('alertdialog', { name: 'Delete the draft of Night shift?' }));
  await app.user.click(question.getByRole('button', { name: 'Delete' }));
  await waitFor(() => expect(api.asked(remove)).toEqual(['version=3']));
});
