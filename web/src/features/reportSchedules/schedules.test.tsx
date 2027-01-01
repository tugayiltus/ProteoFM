// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { ADA } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, chooseEntry, listOf, rowOf } from '../../../test/queries';
import { COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';
import {
  CLOSED_PLAN, FAILED_RUN, HOMELESS_RUN, MY_RUN, onReportSchedules, REFUSED_RUN, RUNS, SCHEDULES, SENT_RUN, STOPPED_PLAN, WAITING_RUN, WEEKLY_WORK,
} from '../../../test/reportSchedules';

const PLANS = '/reports/schedules';
const DELIVERIES = `${PLANS}?tab=deliveries`;
const CREATE = `POST ${SCHEDULES}`;

const planning = (more: Record<string, Handler | Reply> = {}) => onReportSchedules(onReportCatalogue(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);
type App = Awaited<ReturnType<typeof openApp>>;
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
type InDialog = Awaited<ReturnType<typeof dialogOf>>;
const save = ({ user }: App, dialog: InDialog, name = 'Save') => user.click(dialog.getByRole('button', { name, hidden: true }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

/** The button waits for the reports, and a locked button of Astryx still takes the focus. */
async function openNew({ user }: App) {
  const button = await screen.findByRole('button', { name: 'Plan a report' });
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'));
  await user.click(button);
  return dialogOf('Plan a report');
}

/** Fills in a plan for one recipient. */
async function plan(app: App) {
  const dialog = await openNew(app);
  await app.user.type(dialog.getByLabelText(/^Runs until/), '2027-06-30{Enter}');
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' Work of the week ');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Report/ }), COMPLETED_WORK.name);
  expect(dialog.getByText('Each report covers the seven days before it is sent.')).toBeInTheDocument();
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Site whose clock counts/ }), SITE.name);
  expect(dialog.getByText('Time zone: Europe/Istanbul')).toBeInTheDocument();
  const people = await dialog.findByRole('button', { name: /^Recipients/ });
  await app.user.click(people);
  await app.user.click(await listOf(people).findByRole('option', { name: ADA.displayName, hidden: true }));
  return dialog;
}

test('a report is planned for people who can open it, by the clock of a site', async () => {
  const server = planning({ [CREATE]: () => WEEKLY_WORK });
  const app = await openApp(PLANS, server);
  await save(app, await plan(app));
  await closed();
  expect(server.sent(CREATE)).toEqual([{
    name: 'Work of the week', reportId: COMPLETED_WORK.id, facilityId: SITE.id, filter: {}, format: 'Pdf', language: null, frequency: 'Weekly', day: 1, minute: 420,
    recipientIds: [ADA.id], validUntil: '2027-06-30',
  }]);
  expect(server.asked(`GET ${SCHEDULES}/recipients`)[0]).toBe(`reportId=${COMPLETED_WORK.id}`);
});

test('a plan can have one language for everybody, and the first choice leaves it to each recipient', async () => {
  const server = planning({ [CREATE]: () => WEEKLY_WORK });
  const app = await openApp(PLANS, server);
  const dialog = await plan(app);
  const language = dialog.getByRole('combobox', { name: /^Language of the mail and the file/ });
  expect(language).toHaveTextContent('Language of each recipient');
  expect(dialog.getByText(/^Everyone gets the mail in their own language/)).toBeInTheDocument();
  await app.user.click(language);
  const options = await listOf(language).findAllByRole('option', { hidden: true });
  expect(options.map(({ textContent }) => textContent)).toEqual(['Language of each recipient', 'English', 'Türkçe', 'Deutsch', 'Français', 'Español']);
  await app.user.click(listOf(language).getByRole('option', { name: 'Français', hidden: true }));
  expect(await dialog.findByText('Everyone gets the mail and the file in this language.')).toBeInTheDocument();
  await save(app, dialog);
  await closed();
  expect(server.sent(CREATE)).toEqual([expect.objectContaining({ language: 'fr' })]);
});

test('the language of a plan can be given back to each recipient', async () => {
  const change = `PUT ${SCHEDULES}/${STOPPED_PLAN.id}`;
  const server = planning({ [change]: () => undefined });
  const app = await openApp(PLANS, server);
  await chooseAction(app.user, STOPPED_PLAN.name, 'Change and start again');
  const dialog = await dialogOf('Change and start again');
  const language = dialog.getByRole('combobox', { name: /^Language of the mail and the file/ });
  expect(language).toHaveTextContent('Deutsch');
  await app.user.click(language);
  await app.user.click(await listOf(language).findByRole('option', { name: 'Language of each recipient', hidden: true }));
  await save(app, dialog, 'Save and start again');
  await closed();
  expect(server.sent(change)).toEqual([expect.objectContaining({ plan: expect.objectContaining({ language: null }) as unknown })]);
});

test('a refused language is told beside its field and keeps the entries', async () => {
  const app = await openApp(PLANS, planning({ [CREATE]: () => problem(400, 'validation.failed', { errors: { language: ['not_supported'] } }) }));
  const dialog = await plan(app);
  await save(app, dialog);
  const language = dialog.getByRole('combobox', { name: /^Language of the mail and the file/, hidden: true });
  await waitFor(() => expect(language).toBeInvalid());
  expect(dialog.getAllByText('Choose a value from the list.').length).toBeGreaterThan(0);
  expect(dialog.getByRole('textbox', { name: /^Name/, hidden: true })).toHaveValue(' Work of the week ');
});

test('a plan that says nothing is not sent', async () => {
  const server = planning();
  const app = await openApp(PLANS, server);
  await save(app, await openNew(app));
  expect(server.sent(CREATE)).toEqual([]);
});

test.each([
  ['report_schedule.limit_reached', 'You can have 20 planned reports at a time. Stop one first.'],
  ['report_schedule.recipient_without_right', 'Not every recipient can open this report. Choose other people.'],
])('%s is told and keeps the entries', async (code, text) => {
  const app = await openApp(PLANS, planning({ [CREATE]: () => problem(409, code) }));
  const dialog = await plan(app);
  await save(app, dialog);
  await expectAlert(text);
  expect(dialog.getByRole('textbox', { name: /^Name/, hidden: true })).toHaveValue(' Work of the week ');
});

test('the list tells the next delivery and why a plan does not run', async () => {
  await openApp(PLANS, planning());
  const active = await rowOf(WEEKLY_WORK.name);
  expect(active.getByText('Active')).toBeInTheDocument();
  expect(await active.findByText('Europe/Istanbul')).toBeInTheDocument();
  expect(active.getByText(/^Next: /)).toBeInTheDocument();
  expect(active.queryByText(/^Language: /)).toBeNull();
  expect((await rowOf(STOPPED_PLAN.name)).getByText('Language: Deutsch')).toBeInTheDocument();
  const refused = await rowOf(CLOSED_PLAN.name);
  expect(refused.getByText('Stopped: your right is missing')).toBeInTheDocument();
  expect(refused.getByText(/^You could not open this report yourself when it was due/)).toBeInTheDocument();
  expect((await rowOf(STOPPED_PLAN.name)).getByText('Bora Kaya (cannot open this report)')).toBeInTheDocument();
});

test('a plan stops only after a question', async () => {
  const stop = `POST ${SCHEDULES}/${WEEKLY_WORK.id}/stop`;
  const server = planning({ [stop]: () => undefined });
  const { user } = await openApp(PLANS, server);
  await chooseAction(user, WEEKLY_WORK.name, 'Stop plan');
  const question = within(await screen.findByRole('alertdialog', { name: `Stop ${WEEKLY_WORK.name}?` }));
  expect(question.getByText(/^Nothing more is sent, and deliveries that wait are cancelled/)).toBeInTheDocument();
  expect(server.sent(stop)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Stop plan' }));
  await waitFor(() => expect(server.sent(stop)).toEqual([{ version: WEEKLY_WORK.version }]));
  await waitFor(() => expect(server.asked(`GET ${SCHEDULES}`)).toHaveLength(2));
});

test('a stopped plan starts again through its entries, without a person who left the list', async () => {
  const change = `PUT ${SCHEDULES}/${STOPPED_PLAN.id}`;
  const server = planning({ [change]: () => undefined });
  const app = await openApp(PLANS, server);
  await chooseAction(app.user, STOPPED_PLAN.name, 'Change and start again');
  const dialog = await dialogOf('Change and start again');
  expect(dialog.getByText('This report looks ahead. Each one covers a month from the day on which it is sent.')).toBeInTheDocument();
  const people = await dialog.findByRole('button', { name: /^Recipients/ });
  await app.user.click(people);
  await app.user.click(await listOf(people).findByRole('option', { name: 'Bora Kaya (cannot open this report)', hidden: true }));
  await save(app, dialog, 'Save and start again');
  await closed();
  expect(server.sent(change)).toEqual([{
    version: STOPPED_PLAN.version,
    plan: {
      name: STOPPED_PLAN.name, reportId: STOPPED_PLAN.reportId, facilityId: SITE.id, filter: { facilityId: SITE.id }, format: 'Xlsx', language: 'de',
      frequency: 'Monthly', day: 5, minute: 420, recipientIds: [ADA.id], validUntil: '2027-06-30',
    },
  }]);
});

test('a newer version in between loses no entry', async () => {
  const one = `${SCHEDULES}/${WEEKLY_WORK.id}`;
  const newer = WEEKLY_WORK.version + 1;
  const server = planning({
    [`PUT ${one}`]: (body) => ((body as { version: number }).version === newer ? undefined : problem(409, 'version.conflict')),
    [`GET ${one}`]: () => ({ ...WEEKLY_WORK, version: newer }),
  });
  const app = await openApp(PLANS, server);
  await chooseAction(app.user, WEEKLY_WORK.name, 'Change plan');
  const dialog = await dialogOf('Change plan');
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await save(app, dialog);
  await expectAlert('Someone else has changed this in the meantime.');
  await app.user.click(dialog.getByRole('button', { name: 'Load the current version' }));
  expect(await dialog.findByText('Your entries are still here. If you save now, they replace the newer version.')).toBeInTheDocument();
  await save(app, dialog);
  await closed();
  expect(server.sent(`PUT ${one}`).at(-1)).toMatchObject({ version: newer, plan: { name: `${WEEKLY_WORK.name} 2` } });
});

test('the deliveries of one plan can be read, and then those of all again', async () => {
  const server = planning();
  const { address, user } = await openApp(PLANS, server);
  await chooseAction(user, WEEKLY_WORK.name, 'Show deliveries');
  await rowOf(WAITING_RUN.name);
  expect(address()).toContain(`schedule=${WEEKLY_WORK.id}`);
  expect(new URLSearchParams(server.asked(`GET ${RUNS}`).at(-1)).get('scheduleId')).toBe(WEEKLY_WORK.id);
  await user.click(screen.getByRole('button', { name: 'Show the deliveries of all plans' }));
  await waitFor(() => expect(new URLSearchParams(server.asked(`GET ${RUNS}`).at(-1)).has('scheduleId')).toBe(false));
});

test('each delivery tells what became of it', async () => {
  await openApp(DELIVERIES, planning());
  const failed = await rowOf(FAILED_RUN.name);
  expect(failed.getByText('Failed')).toBeInTheDocument();
  expect(failed.getByText('The mail server could not be reached. Try again later.')).toBeInTheDocument();
  expect(failed.getByText('Attempts: 5')).toBeInTheDocument();
  expect((await rowOf(HOMELESS_RUN.name)).getByText(/^The recipient has no email address/)).toBeInTheDocument();
  expect((await rowOf(REFUSED_RUN.name)).getByText(/^The recipient could not open this report any more/)).toBeInTheDocument();
  expect((await rowOf(SENT_RUN.name)).getByText(/^The link works until /)).toBeInTheDocument();
});

test('only who planned a delivery can try it again or cancel it', async () => {
  await openApp(DELIVERIES, planning());
  const mine = await rowOf(MY_RUN.name);
  expect(mine.getByText('You')).toBeInTheDocument();
  expect(mine.queryByRole('button')).toBeNull();
  expect(mine.getByRole('link', { name: MY_RUN.name })).toHaveAttribute('href', `/reports/runs/${MY_RUN.id}`);
  expect((await rowOf(WAITING_RUN.name)).queryByRole('link')).toBeNull();
});

test('a failed delivery is tried again with its version', async () => {
  const retry = `POST ${RUNS}/${FAILED_RUN.id}/retry`;
  const server = planning({ [retry]: () => undefined });
  const { user } = await openApp(DELIVERIES, server);
  await chooseAction(user, FAILED_RUN.name, 'Try again');
  await waitFor(() => expect(server.sent(retry)).toEqual([{ version: FAILED_RUN.version }]));
  await waitFor(() => expect(server.asked(`GET ${RUNS}`)).toHaveLength(2));
  expect(await screen.findByText('The delivery is tried again. The list shows what becomes of it.')).toBeVisible();
  expect(alertText()).toBe('');
});

test('cancelling a sent delivery says that the link stops, and tells when it is too late', async () => {
  const cancel = `POST ${RUNS}/${SENT_RUN.id}/cancel`;
  const server = planning({ [cancel]: () => problem(409, 'report_run.finished') });
  const { user } = await openApp(DELIVERIES, server);
  await chooseAction(user, SENT_RUN.name, 'Cancel delivery');
  const question = within(await screen.findByRole('alertdialog', { name: 'Cancel delivery' }));
  expect(question.getByText(/Its link stops working at once/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Cancel delivery' }));
  await waitFor(() => expect(server.sent(cancel)).toEqual([{ version: SENT_RUN.version }]));
  await expectAlert('This is not possible any more, because the delivery has a result.');
});

test('a last day that cannot be read stops the plan', async () => {
  const server = planning({ [CREATE]: () => WEEKLY_WORK });
  const app = await openApp(PLANS, server);
  const dialog = await plan(app);
  const day = dialog.getByLabelText<HTMLInputElement>(/^Runs until/);
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await save(app, dialog);
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(CREATE)).toEqual([]);
});
