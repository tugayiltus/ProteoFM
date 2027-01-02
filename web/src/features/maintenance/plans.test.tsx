// @vitest-environment jsdom
import { focusManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import {
  ACTIVE_PLAN, CONFLICT, DRAFT_PLAN, KEPT_PLAN, MOVED_PERIOD, onMaintenance, PLANS, PREVIEW, REVISION, STALE_PLAN, SUSPENDED_PLAN,
  TERMS,
} from '../../../test/maintenance';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { OLD_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { chooseAction, chooseEntry, listOf, rowOf } from '../../../test/queries';
import { TEAMS } from '../../../test/teams';
import { WATER, WORK_TYPES } from '../../../test/workCatalog';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${PLANS}`;
const CREATE = `POST ${PLANS}`;
const LOOK = `POST ${PLANS}/preview`;
const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

const plans = (more: Record<string, Handler | Reply> = {}) => onMaintenance(new FakeApi({
  'GET /me': may(PLANNER),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
})).on(more);

/** The answer of the server when a plan names a procedure that new work cannot get. */
const GONE = () => problem(422, 'work_order.wrong_target', { errors: { procedureId: ['not_supported'] } });

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const confirm = async (app: App, name: string) => {
  await press(app, name);
  await app.user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
};
const pageOf = ({ id }: { id: string }) => `/maintenance/plans/${id}`;

async function fillIn(app: App) {
  const { user } = app;
  await user.type(await screen.findByRole('textbox', { name: /^Subject/ }), ' Check the pump ');
  await user.type(screen.getByRole('textbox', { name: /^Description/ }), TERMS.description);
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Work type/ }), 'Inspection');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Category/ }), WATER.name);
  await user.type(screen.getByRole('spinbutton', { name: /^Estimated time/ }), '90');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Person/ }), CAN.name);
  await user.type(screen.getByLabelText(/^First day/), '2027-01-31{Enter}');
}

test('the list shows the state in words, who maintains, how often and when next', async () => {
  await openApp('/maintenance/plans', plans());
  const active = await rowOf('Check the pump');
  expect(active.getByRole('link', { name: 'Check the pump' })).toHaveAttribute('href', pageOf(ACTIVE_PLAN));
  expect(active.getByText('Active')).toBeInTheDocument();
  expect(active.getByText('Can Demir')).toBeInTheDocument();
  expect(active.getByText('1 week')).toBeInTheDocument();
  expect(active.getByText('Jan 20, 2027, 8:00 AM')).toBeInTheDocument();
  expect((await rowOf('Grease the motor')).getByText('Suspended')).toBeInTheDocument();
  expect((await rowOf('Clean the pump')).getByText('Draft')).toBeInTheDocument();
});

test('a plan is published, suspended and resumed in its row, with the version of its page', async () => {
  const step = (plan: { id: string }, name: string) => `POST ${PLANS}/${plan.id}/${name}`;
  const [publish, suspend, resume] = [step(DRAFT_PLAN, 'publish'), step(ACTIVE_PLAN, 'suspend'), step(SUSPENDED_PLAN, 'resume')];
  const server = plans({ [publish]: () => DRAFT_PLAN, [suspend]: () => ACTIVE_PLAN, [resume]: () => SUSPENDED_PLAN });
  const app = await openApp('/maintenance/plans', server);

  await chooseAction(app.user, 'Clean the pump', 'Publish');
  const asked = within(await screen.findByRole('dialog', { name: 'Publish' }));
  expect(asked.getByText('From now on this plan makes work orders at its dates.')).toBeInTheDocument();
  expect(server.sent(publish)).toEqual([]);
  await app.user.click(asked.getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(publish)).toEqual([{ version: 1 }]);

  await chooseAction(app.user, 'Check the pump', 'Suspend');
  await app.user.type(await screen.findByRole('textbox', { name: /^Reason/ }), 'The pump is in repair.');
  await app.user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Suspend' }));
  await waitFor(() => expect(server.sent(suspend)).toEqual([{ version: 4, reason: 'The pump is in repair.' }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  await chooseAction(app.user, 'Grease the motor', 'Resume');
  await app.user.click(within(await screen.findByRole('dialog', { name: 'Resume' })).getByRole('button', { name: 'Resume' }));
  await waitFor(() => expect(server.sent(resume)).toEqual([{ version: 7 }]));
});

test('a step that the server refuses in the list leads to the page of the plan', async () => {
  const resume = `POST ${PLANS}/${SUSPENDED_PLAN.id}/resume`;
  const app = await openApp('/maintenance/plans', plans({ [resume]: () => problem(409, 'maintenance.conflict') }));
  await chooseAction(app.user, 'Grease the motor', 'Resume');
  const dialog = within(await screen.findByRole('dialog', { name: 'Resume' }));
  await app.user.click(dialog.getByRole('button', { name: 'Resume' }));
  expect(await dialog.findByRole('link', { name: 'Back to the plan' })).toHaveAttribute('href', pageOf(SUSPENDED_PLAN));
});

test('search, state and site go to the server and stay in the address', async () => {
  const server = plans();
  const app = await openApp(`/maintenance/plans?search=pump&site=${SITE.id}`, server);
  await rowOf('Check the pump');
  const state = screen.getByRole('combobox', { name: /^State/ });
  await app.user.click(state);
  await app.user.click(await listOf(state).findByRole('option', { name: 'Suspended', hidden: true }));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(LIST).at(-1))))
    .toMatchObject({ search: 'pump', facilityId: SITE.id, state: 'Suspended', page: '1' }));
  expect(app.address()).toContain('state=Suspended');
});

test('only people who plan work find the plans in the navigation', async () => {
  await openApp('/menu', plans());
  expect((await screen.findAllByRole('link', { name: 'Maintenance plans' }))[0]).toHaveAttribute('href', '/maintenance/plans');
  expect(screen.getAllByRole('link', { name: 'Maintenance calendar' })[0]).toHaveAttribute('href', '/maintenance/calendar');
});

test('people who only see work do not find the plans in the navigation', async () => {
  await openApp('/menu', plans({ 'GET /me': may(['ViewWorkOrders', 'ViewAssets']) }));
  await screen.findAllByRole('link', { name: 'Work orders' });
  expect(screen.queryByRole('link', { name: 'Maintenance plans' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Maintenance calendar' })).not.toBeInTheDocument();
});

test('the preview shows place, start, end and the day of the work, and saves nothing', async () => {
  const server = plans({ [LOOK]: () => PREVIEW, [CREATE]: () => DRAFT_PLAN });
  const app = await openApp(`/maintenance/plans/new?asset=${BOOSTER.id}`, server);
  await fillIn(app);
  await press(app, 'Show the preview');
  const table = within(await screen.findByRole('table', { name: 'Preview of the periods' }));
  // The plan starts on 31 January. The short month has its last day.
  expect(table.getByText('Feb 28, 2027')).toBeInTheDocument();
  expect(table.getByText('Feb 28, 2027, 8:00 AM')).toBeInTheDocument();
  expect(table.getByText('Feb 28, 2027, 9:30 AM')).toBeInTheDocument();
  expect(table.getByText('Feb 26, 2027, 8:00 AM')).toBeInTheDocument();
  expect(screen.getByText('90 minutes')).toBeInTheDocument();
  expect(screen.getByText('Main site › Laboratory')).toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  // A change makes the preview old, and the page says so.
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'twice');
  expect(await screen.findByText('You have changed the plan since this preview. Show it again.')).toBeInTheDocument();
});

test('a new plan is saved as a draft with everything that was entered', async () => {
  const server = plans({ [CREATE]: () => DRAFT_PLAN });
  const app = await openApp(`/maintenance/plans/new?asset=${BOOSTER.id}`, server);
  await fillIn(app);
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(DRAFT_PLAN)));
  expect(server.sent(CREATE)).toEqual([{
    assetId: BOOSTER.id,
    terms: { ...TERMS, priority: 'None', unit: 'Month', startsOn: '2027-01-31', months: [], warningDays: 0 },
  }]);
  expect(await screen.findByText('This plan is a draft. It makes no work before it is published.')).toBeInTheDocument();
});

test('a new plan gets a published procedure that is in use', async () => {
  const server = plans({ ...procedureServer().routes, [CREATE]: () => DRAFT_PLAN });
  const app = await openApp(`/maintenance/plans/new?asset=${BOOSTER.id}`, server);
  await fillIn(app);
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  expect(Object.fromEntries(new URLSearchParams(server.asked(`GET ${PROCEDURES}`).at(-1)))).toMatchObject({ active: 'true', published: 'true' });
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(DRAFT_PLAN)));
  expect(server.sent(CREATE)).toMatchObject([{ terms: { procedureId: PUMP_ROUND.id } }]);
});

test('the page of a plan leads to its procedure, and the form takes another one', async () => {
  const change = `PUT ${PLANS}/${STALE_PLAN.id}`;
  const server = plans({ ...procedureServer().routes, [`GET ${PLANS}/${STALE_PLAN.id}`]: () => STALE_PLAN, [change]: () => STALE_PLAN });
  const app = await openApp(pageOf(STALE_PLAN), server);
  expect(await screen.findByRole('link', { name: 'OLD-1 Old round' })).toHaveAttribute('href', `/procedures/${OLD_ROUND.id}`);

  await app.user.click(screen.getByRole('link', { name: 'Edit' }));
  (await screen.findByRole('button', { name: /OLD-1 Old round/ })).focus();
  await app.user.keyboard('{Delete}');
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(STALE_PLAN)));
  expect(server.sent(change)).toEqual([{
    version: STALE_PLAN.version, reason: null, terms: { ...TERMS, title: 'Clean the pump', procedureId: PUMP_ROUND.id },
  }]);
});

test('a procedure that was archived after the draft is told at its field, and the plan is saved without it', async () => {
  const change = `PUT ${PLANS}/${STALE_PLAN.id}`;
  const server = plans({
    [`GET ${PLANS}/${STALE_PLAN.id}`]: () => STALE_PLAN,
    [`GET ${PROCEDURES}`]: () => ({ items: [], total: 0 }),
    [change]: (body) => ((body as { terms: typeof TERMS }).terms.procedureId ? GONE() : DRAFT_PLAN),
  });
  const app = await openApp(`${pageOf(STALE_PLAN)}/edit`, server);
  const chosen = await screen.findByRole('button', { name: /OLD-1 Old round/ });
  expect(chosen).not.toHaveAccessibleDescription(/cannot be used any more/);
  await press(app, 'Save as draft');
  await waitFor(() => expect(chosen).toHaveAccessibleDescription(/This procedure cannot be used any more/));
  expect(app.address()).toBe(`${pageOf(STALE_PLAN)}/edit`);

  chosen.focus();
  await app.user.keyboard('{Delete}');
  await waitFor(() => expect(screen.queryByRole('button', { name: /OLD-1 Old round/ })).not.toBeInTheDocument());
  expect(screen.getByRole('combobox', { name: /^Procedure/ })).not.toHaveAccessibleDescription(/cannot be used any more/);
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(STALE_PLAN)));
  expect(server.sent(change)).toMatchObject([{ terms: { procedureId: OLD_ROUND.id } }, { terms: { procedureId: null } }]);
});

test('a published plan keeps its archived procedure, and its page and its form say so', async () => {
  const change = `PUT ${PLANS}/${KEPT_PLAN.id}`;
  const server = plans({
    [`GET ${PLANS}/${KEPT_PLAN.id}`]: () => KEPT_PLAN,
    [`GET ${PROCEDURES}/${OLD_ROUND.id}`]: () => OLD_ROUND,
    [LOOK]: () => PREVIEW,
    [change]: () => KEPT_PLAN,
  });
  const app = await openApp(pageOf(KEPT_PLAN), server);
  const note = /^This procedure is archived. Work of this plan goes on with its last version/;
  expect(await screen.findByText(note)).toBeInTheDocument();

  await app.user.click(screen.getByRole('link', { name: 'Edit' }));
  const chosen = await screen.findByRole('button', { name: /OLD-1 Old round/ });
  expect(await screen.findByText(note)).toBeInTheDocument();
  // The server refuses an archived procedure in a preview, because a preview names no plan.
  await press(app, 'Show the preview');
  await waitFor(() => expect(server.sent(LOOK)).toMatchObject([{ terms: { procedureId: null } }]));
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(KEPT_PLAN)));
  await waitFor(() => expect(chosen).not.toBeInTheDocument());
  expect(server.sent(change)).toMatchObject([{ terms: { procedureId: OLD_ROUND.id } }]);
});

test('a published plan whose procedure is in use has no note about the archive', async () => {
  const { id, code, title } = PUMP_ROUND;
  const current = { ...REVISION, terms: { ...TERMS, procedureId: id }, procedure: { id, code, title } };
  const read = `GET ${PROCEDURES}/${id}`;
  const server = plans({
    ...procedureServer().routes, [`GET ${PLANS}/${ACTIVE_PLAN.id}`]: () => ({ ...ACTIVE_PLAN, current, revisions: [current] }),
  });
  const app = await openApp(pageOf(ACTIVE_PLAN), server);
  expect(await screen.findByRole('link', { name: 'PMP-1 Pump round' })).toBeInTheDocument();
  await waitFor(() => expect(server.asked(read)).not.toHaveLength(0));
  // The form starts with the answer that the page has read.
  await app.user.click(screen.getByRole('link', { name: 'Edit' }));
  expect(await screen.findByRole('button', { name: /PMP-1 Pump round/ })).toBeInTheDocument();
  expect(screen.queryByText(/^This procedure is archived/)).not.toBeInTheDocument();
});

test('a publication that an archived procedure stops names the procedure', async () => {
  const server = plans({ [`GET ${PLANS}/${STALE_PLAN.id}`]: () => STALE_PLAN, [`POST ${PLANS}/${STALE_PLAN.id}/publish`]: GONE });
  const app = await openApp(pageOf(STALE_PLAN), server);
  await press(app, 'Publish');
  const question = within(await screen.findByRole('alertdialog', { name: 'Publish' }));
  await app.user.click(question.getByRole('button', { name: 'Cancel' }));
  expect(server.sent(`POST ${PLANS}/${STALE_PLAN.id}/publish`)).toEqual([]);
  await confirm(app, 'Publish');
  expect(await screen.findByText(/^This procedure cannot be used any more/)).toBeInTheDocument();
  // The sentence for a person, a team or a type would only repeat it.
  expect(screen.queryByText(/^Something that this plan names/)).not.toBeInTheDocument();
});

test('a refused plan keeps its entries and marks the field', async () => {
  const server = plans({ [CREATE]: () => problem(400, 'validation.failed', { errors: { warningDays: ['maintenance.warning_range'] } }) });
  const app = await openApp(`/maintenance/plans/new?asset=${BOOSTER.id}`, server);
  await fillIn(app);
  await press(app, 'Save as draft');
  await waitFor(() => expect(screen.getByRole('spinbutton', { name: /^Days before/ })).toHaveAccessibleDescription(/Enter 0 to 90 days/));
  expect(screen.getByRole('textbox', { name: /^Subject/ })).toHaveValue(' Check the pump ');
  expect(screen.getByRole('spinbutton', { name: /^Estimated time/ })).toHaveValue('90');
});

test('other dates need a reason, and the change waits as a draft', async () => {
  const change = `PUT ${PLANS}/${ACTIVE_PLAN.id}`;
  const server = plans({ [change]: () => ACTIVE_PLAN });
  const app = await openApp(`${pageOf(ACTIVE_PLAN)}/edit`, server);
  const day = await screen.findByLabelText(/^First day/);
  await app.user.clear(day);
  await app.user.type(day, '2027-01-05{Enter}');
  await press(app, 'Save as draft');
  const reason = screen.getByRole('textbox', { name: /^Reason/ });
  await waitFor(() => expect(reason).toHaveAccessibleDescription(/Fill in this field\./));
  expect(server.sent(change)).toEqual([]);

  await app.user.type(reason, 'The site is closed on Mondays.');
  await press(app, 'Save as draft');
  await waitFor(() => expect(app.address()).toBe(pageOf(ACTIVE_PLAN)));
  expect(server.sent(change)).toEqual([{
    version: 4, reason: 'The site is closed on Mondays.', terms: { ...TERMS, startsOn: '2027-01-05' },
  }]);
});

test('a plan with a conflict is not published silently: another date with a reason solves it', async () => {
  const [change, publish] = [`PUT ${PLANS}/${DRAFT_PLAN.id}`, `POST ${PLANS}/${DRAFT_PLAN.id}/publish`];
  let plan = DRAFT_PLAN;
  const server = plans({
    [`GET ${PLANS}/${DRAFT_PLAN.id}`]: () => plan,
    [`GET ${PLANS}/${DRAFT_PLAN.id}/conflicts`]: () => [CONFLICT, { ...CONFLICT, kind: 'Asset', planId: null, title: null }],
    [change]: () => {
      const draft = { ...REVISION, terms: { ...TERMS, title: 'Clean the pump', startsOn: '2027-01-06' }, number: 2, publishedAt: null };
      plan = { ...DRAFT_PLAN, version: 2, draft, revisions: [draft] };
      return plan;
    },
    [publish]: () => {
      if (plan.version === 1) {
        return problem(409, 'maintenance.conflict');
      }

      plan = { ...plan, version: 3, state: 'Active', current: plan.draft, draft: null };
      return plan;
    },
  });
  const app = await openApp(pageOf(DRAFT_PLAN), server);
  await confirm(app, 'Publish');
  await expectAlert('Another plan needs the same asset, person or team at this time.');
  const conflicts = within(await screen.findByRole('table', { name: 'Conflicts with other plans' }));
  expect(conflicts.getByText('Person')).toBeInTheDocument();
  expect(conflicts.getByRole('link', { name: 'Grease the motor' })).toHaveAttribute('href', pageOf(SUSPENDED_PLAN));
  // The plan of a site that the person does not plan for has no name here.
  expect(conflicts.getByText('A plan that you may not see')).toBeInTheDocument();

  await press(app, 'Choose another date');
  const dialog = within(await screen.findByRole('dialog', { name: 'Choose another date' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveAccessibleDescription(/Fill in this field\./));
  const day = dialog.getByLabelText(/^First day/);
  await app.user.clear(day);
  await app.user.type(day, '2027-01-06{Enter}');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can greases the motor at that time.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(change)).toEqual([{
    version: 1, reason: 'Can greases the motor at that time.', terms: { ...TERMS, title: 'Clean the pump', startsOn: '2027-01-06' },
  }]);

  await confirm(app, 'Publish');
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Publish' })).not.toBeInTheDocument());
  expect(server.sent(publish)).toEqual([{ version: 1 }, { version: 2 }]);
  expect(screen.queryByRole('table', { name: 'Conflicts with other plans' })).not.toBeInTheDocument();
});

/** Publishes a plan that has a conflict, and opens the dialog for another date. */
async function openOtherDate(server: FakeApi) {
  server.on({
    [`GET ${PLANS}/${DRAFT_PLAN.id}/conflicts`]: () => [CONFLICT],
    [`POST ${PLANS}/${DRAFT_PLAN.id}/publish`]: () => problem(409, 'maintenance.conflict'),
  });
  const app = await openApp(pageOf(DRAFT_PLAN), server);
  await confirm(app, 'Publish');
  await press(app, 'Choose another date');
  const dialog = within(await screen.findByRole('dialog', { name: 'Choose another date' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can is away.');
  return { app, dialog };
}

afterEach(() => focusManager.setFocused(undefined));

test('another date does not overwrite a change that somebody else made behind the open dialog', async () => {
  const [one, change] = [`GET ${PLANS}/${DRAFT_PLAN.id}`, `PUT ${PLANS}/${DRAFT_PLAN.id}`];
  const server = plans({ [change]: () => problem(409, 'version.conflict') });
  const { app, dialog } = await openOtherDate(server);
  const draft = { ...REVISION, terms: { ...TERMS, title: 'Clean both pumps' }, publishedAt: null };
  server.on({ [one]: () => ({ ...DRAFT_PLAN, version: 9, draft, revisions: [draft] }) });
  act(() => {
    focusManager.setFocused(false);
    focusManager.setFocused(true);
  });
  // The page behind the dialog shows the change already.
  await screen.findAllByText('Clean both pumps');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  expect(server.sent(change)).toEqual([{ version: 1, reason: 'Can is away.', terms: { ...TERMS, title: 'Clean the pump' } }]);
  expect(dialog.getByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
});

test.each([
  [{ endsOn: ['recurrence.ends_too_early'] }, 'No work would be made before this date. Choose a later one.'],
  [{ assigneeId: ['invalid'] }, /^Something that this plan names cannot be used any more/],
])('a refusal of a field that the dialog does not have is said in words', async (errors, text) => {
  const { app, dialog } = await openOtherDate(plans({ [`PUT ${PLANS}/${DRAFT_PLAN.id}`]: () => problem(400, 'validation.failed', { errors }) }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText(text)).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Can is away.');
});

test('a plan that names somebody who left says how to go on', async () => {
  const publish = `POST ${PLANS}/${DRAFT_PLAN.id}/publish`;
  const app = await openApp(pageOf(DRAFT_PLAN), plans({
    [publish]: () => problem(400, 'validation.failed', { errors: { assigneeId: ['invalid'] } }),
  }));
  await confirm(app, 'Publish');
  expect(await screen.findByText(/^Something that this plan names cannot be used any more/)).toBeInTheDocument();
});

test('a plan is suspended with a reason and goes on again', async () => {
  const [suspend, resume] = [`POST ${PLANS}/${ACTIVE_PLAN.id}/suspend`, `POST ${PLANS}/${SUSPENDED_PLAN.id}/resume`];
  const server = plans({ [suspend]: () => ACTIVE_PLAN, [resume]: () => SUSPENDED_PLAN });
  const app = await openApp(pageOf(ACTIVE_PLAN), server);
  await press(app, 'Suspend');
  const dialog = within(await screen.findByRole('dialog', { name: 'Suspend' }));
  expect(dialog.getByText(/Open work stays open\./)).toBeInTheDocument();
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is in repair.');
  await app.user.click(dialog.getByRole('button', { name: 'Suspend' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(suspend)).toEqual([{ version: 4, reason: 'The pump is in repair.' }]);

  await app.router.navigate(pageOf(SUSPENDED_PLAN));
  expect(await screen.findByText('The motor is in repair.')).toBeInTheDocument();
  await confirm(app, 'Resume');
  await waitFor(() => expect(server.sent(resume)).toEqual([{ version: 7 }]));
});

test('a period keeps its first target and shows who moved it why', async () => {
  const move = `POST ${PLANS}/${ACTIVE_PLAN.id}/occurrences/${MOVED_PERIOD.periodOn}/reschedule`;
  let answers = 0;
  const server = plans({
    [move]: () => {
      answers++;
      return answers === 1 ? problem(400, 'validation.failed', { errors: { dueOn: ['maintenance.due_range'] } }) : MOVED_PERIOD;
    },
  });
  const app = await openApp(`${pageOf(ACTIVE_PLAN)}/periods/${MOVED_PERIOD.periodOn}`, server);
  const history = within(await screen.findByRole('table', { name: 'Changes of the date' }));
  expect(history.getByText('Jan 18, 2027, 8:00 AM')).toBeInTheDocument();
  expect(history.getByText('Jan 20, 2027, 8:00 AM')).toBeInTheDocument();
  expect(history.getByText('The spare part comes on Tuesday.')).toBeInTheDocument();
  expect(history.getByText('Ada Yılmaz')).toBeInTheDocument();

  await press(app, 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  expect(dialog.getByText('First due: Jan 18, 2027, 8:00 AM. This date stays in the record.')).toBeInTheDocument();
  const day = await dialog.findByLabelText(/^New day/);
  await app.user.clear(day);
  await app.user.type(day, '2027-01-22{Enter}');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The part is late.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  // The refusal stands beside the day, and nothing that was entered is lost.
  await waitFor(() => expect(day).toHaveAccessibleDescription(/Choose a time in the coming 366 days/));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('The part is late.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(move).at(-1)).toEqual({ version: 4, dueOn: '2027-01-22', localMinute: 480, reason: 'The part is late.' });
});
