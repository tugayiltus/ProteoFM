// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { NIGHT, TEAMS } from '../../../test/teams';
import { DRIP, PUMP_CHECK, workItem } from '../../../test/workOrders';
import {
  OLD_ROLE, OWN_NAMES, PROFILE_LIST, PROFILES, READER, REPORT_RULE, RULE_LIST, RULES, TRIAL, WATER_RULE, workflowAnswers,
} from '../../../test/workflows';
import { readRule, ruleValues } from './ruleForm';

const PAGE = '/admin/workflows';
const RULE_PAGE = `${PAGE}/${WATER_RULE.id}`;
const me = (more: Parameters<typeof account>[0] = {}) => account({ permissions: WHOLE_ORGANIZATION, ...more });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': me(),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  ...workflowAnswers(),
  ...more,
});

test.each(RULES)('the form gives back the rule "$name" as it was', ({ name, definition }) => {
  expect(readRule(ruleValues(name, definition))).toEqual({ definition, wrong: {} });
});

test.each([
  [{ action: 'Assign' }, 'definition.action'],
  [{ action: 'Assign', targetKind: 'team' }, 'team'],
  [{ action: 'Notify' }, 'recipients'],
  [{ action: 'FollowUp', days: '366' }, 'definition.action.followUp.dueInDays'],
  [{ action: 'FollowUp', days: '1.5' }, 'definition.action.followUp.dueInDays'],
])('the form %j still misses %s', (values, field) => {
  expect(Object.keys(readRule({ ...ruleValues('Rule', null), ...values }).wrong)).toEqual([field]);
});

test('a state that was chosen for a change is not sent with new work', () => {
  const { definition } = readRule({ ...ruleValues('Rule', REPORT_RULE.definition), trigger: 'WorkCreated' });
  expect(definition.condition.status).toBeNull();
});

test('the list tells which version of a rule is in force', async () => {
  await openApp(PAGE, server());
  const water = await rowOf(WATER_RULE.name);
  expect(water.getByText('Version 2 in force')).toBeInTheDocument();
  expect(water.getByRole('link', { name: WATER_RULE.name })).toHaveAttribute('href', RULE_PAGE);
  expect((await rowOf(REPORT_RULE.name)).getByText('Not published yet')).toBeInTheDocument();
});

test('what is missing is told before anything is sent, then the rule is added and its page opens', async () => {
  const add = `POST ${RULE_LIST}`;
  const api = server({ [`GET ${RULE_LIST}`]: () => [], [add]: () => WATER_RULE });
  const app = await openApp(PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Add rule' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add rule' }));
  const action = dialog.getByRole('button', { name: /^Then/ });
  await app.user.click(action);
  await app.user.click(await listOf(action).findByRole('option', { name: 'Tell people', hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  await app.user.type(dialog.getByRole('textbox', { name: /^Name of the rule/ }), 'Tell the planner');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Choose at least one of them.');
  expect(api.sent(add)).toEqual([]);

  await app.user.click(dialog.getByRole('checkbox', { name: 'Planner' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(add)).toEqual([{
    name: 'Tell the planner',
    definition: {
      trigger: 'WorkCreated',
      condition: { facilityId: null, workTypeId: null, categoryId: null, priority: null, status: null, isRequest: null },
      action: { kind: 'Notify', target: null, recipients: ['Planner'], followUp: null },
    },
  }]));
  await waitFor(() => expect(app.address()).toBe(RULE_PAGE));
});

test('a draft is changed with its version, and a name that is taken is told', async () => {
  const change = `PUT ${RULE_LIST}/${WATER_RULE.id}`;
  const api = server({ [change]: () => problem(409, 'automation.name_taken') });
  const app = await openApp(RULE_PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Change the draft' }));
  const dialog = within(await screen.findByRole('dialog', { name: `Draft of ${WATER_RULE.name}` }));
  const name = dialog.getByRole('textbox', { name: /^Name of the rule/ });
  await app.user.clear(name);
  await app.user.type(name, 'Water');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('There is already a rule with this name.');
  expect(api.sent(change)).toEqual([{ name: 'Water', definition: WATER_RULE.definition, version: WATER_RULE.version }]);
});

test.each(['soon', '1.5'])('the days "%s" are not a whole number, so nothing is saved', async (days) => {
  const change = `PUT ${RULE_LIST}/${WATER_RULE.id}`;
  const rule = { ...WATER_RULE, definition: REPORT_RULE.definition };
  const api = server({ [`GET ${RULE_LIST}/${WATER_RULE.id}`]: () => rule, [change]: () => rule });
  const app = await openApp(RULE_PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Change the draft' }));
  const dialog = within(await screen.findByRole('dialog', { name: `Draft of ${WATER_RULE.name}` }));
  const field = dialog.getByRole('textbox', { name: /^Days until it is due/ });
  await app.user.clear(field);
  await app.user.type(field, days);
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Enter a number.')).toBeInTheDocument();
  expect(field).toHaveValue(days);
  expect(api.sent(change)).toEqual([]);
});

test('the page of a rule tells in words what the rule does', async () => {
  // A closed version stands in the page as well, with the same words.
  await openApp(RULE_PAGE, server({ [`GET ${RULE_LIST}/${WATER_RULE.id}/versions`]: () => [] }));
  await screen.findByRole('heading', { level: 1, name: WATER_RULE.name });
  expect(await screen.findByText(NIGHT.name)).toBeInTheDocument();
  expect(await screen.findByText(SITE.name)).toBeInTheDocument();
  expect(screen.getByText('A request from the portal')).toBeInTheDocument();
  expect(screen.getByText('Assign the work')).toBeInTheDocument();
});

test('the trial sends the draft and shows what would be done and what would be refused', async () => {
  const api = server();
  const app = await openApp(RULE_PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Try the draft' }));
  expect(await screen.findByText('The newest 60 pieces of work were checked, 30 fit.')).toBeInTheDocument();
  expect(screen.getByText('Only the newest 2 are shown.')).toBeInTheDocument();
  const table = within(screen.getByRole('table', { name: 'Result of the trial' }));
  expect(table.getByRole('link', { name: new RegExp(DRIP.title) })).toBeInTheDocument();
  expect(table.getByText('Would be done')).toBeInTheDocument();
  expect(table.getByText('Would be refused: The work has a planned time of another person.')).toBeInTheDocument();
  expect(api.sent(`POST ${RULE_LIST}/simulate`)).toEqual([{ definition: WATER_RULE.definition }]);
});

test('a trial without a hit says so', async () => {
  const app = await openApp(RULE_PAGE, server({ [`POST ${RULE_LIST}/simulate`]: () => ({ ...TRIAL, fitting: 0, items: [] }) }));
  await app.user.click(await screen.findByRole('button', { name: 'Try the draft' }));
  expect(await screen.findByText('No present work fits the draft.')).toBeInTheDocument();
  expect(screen.queryByRole('table', { name: 'Result of the trial' })).toBeNull();
});

test('a draft is published only after a question, with its version', async () => {
  const publish = `POST ${RULE_LIST}/${WATER_RULE.id}/publish`;
  const api = server({ [publish]: () => ({ ...WATER_RULE, publishedNumber: 3, version: 7 }) });
  const app = await openApp(RULE_PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Publish the draft' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Publish the draft' }));
  expect(api.sent(publish)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Publish the draft' }));
  await waitFor(() => expect(api.sent(publish)).toEqual([{ version: WATER_RULE.version }]));
});

test('a rule that is stopped loses the button, and the title gets the focus', async () => {
  const disable = `POST ${RULE_LIST}/${WATER_RULE.id}/disable`;
  let rule = WATER_RULE;
  const api = server({
    [`GET ${RULE_LIST}/${WATER_RULE.id}`]: () => rule,
    [disable]: () => {
      rule = { ...rule, isActive: false, version: 7 };
      return rule;
    },
  });
  const app = await openApp(RULE_PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Stop the rule' }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Stop the rule' }));
  expect(await screen.findByText('Stopped')).toBeInTheDocument();
  expect(api.sent(disable)).toEqual([{ version: WATER_RULE.version }]);
  expect(screen.queryByRole('button', { name: 'Stop the rule' })).toBeNull();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('the history names the version, the work and the reason of a refusal', async () => {
  await openApp(RULE_PAGE, server());
  const runs = within(await screen.findByRole('table', { name: 'What the rule did' }));
  expect(runs.getByRole('link', { name: new RegExp(PUMP_CHECK.title) })).toBeInTheDocument();
  expect(runs.getByText('Refused: The team, person, place or kind of work does not fit any more.')).toBeInTheDocument();
  // A reason that this page does not know, and work that the person may not see.
  expect(runs.getByText('Refused: The server did not allow it.')).toBeInTheDocument();
  expect(runs.getByText('Work that you cannot see')).toBeInTheDocument();
});

test('an old version can be read as it was', async () => {
  const app = await openApp(RULE_PAGE, server());
  const version = await screen.findByRole('button', { name: 'Version 1' });
  expect(version).toHaveAttribute('aria-expanded', 'false');
  await app.user.click(version);
  expect(version).toHaveAttribute('aria-expanded', 'true');
  expect(await screen.findByText('Tell people')).toBeInTheDocument();
  expect(screen.getByText(/by a former member$/)).toBeInTheDocument();
});

test('an own role offers only the permissions that the person has', async () => {
  const add = `POST ${PROFILE_LIST}`;
  const api = server({ [add]: () => READER });
  const app = await openApp(`${PAGE}?tab=roles`, api);
  await app.user.click(await screen.findByRole('button', { name: 'Add role' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add role' }));
  expect(dialog.getAllByRole('checkbox')).toHaveLength(PROFILES.offered.length);
  await app.user.type(dialog.getByRole('textbox', { name: /^Name of the role/ }), 'Viewer');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Choose at least one permission.');
  expect(api.sent(add)).toEqual([]);
  await app.user.click(dialog.getByRole('checkbox', { name: 'See work' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(add)).toEqual([{ name: 'Viewer', permissions: ['ViewWorkOrders'] }]));
});

test('a role keeps a permission that the person does not have, and the refusal of the server is told', async () => {
  const change = `PUT ${PROFILE_LIST}/${OLD_ROLE.id}`;
  const api = server({ [change]: () => problem(403, 'role.not_held') });
  const app = await openApp(`${PAGE}?tab=roles`, api);
  expect((await rowOf(OLD_ROLE.name)).getByText('Out of use')).toBeInTheDocument();
  await app.user.click((await rowOf(OLD_ROLE.name)).getByRole('button', { name: `Change the role ${OLD_ROLE.name}` }));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByRole('checkbox', { name: 'Manage labels' })).toBeChecked();
  await app.user.click(dialog.getByRole('checkbox', { name: /^In use/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('You can only give permissions that you have yourself in the same place.');
  expect(api.sent(change)).toEqual([{ name: OLD_ROLE.name, permissions: OLD_ROLE.permissions, isActive: true, version: OLD_ROLE.version }]);
});

test('names of a state are saved without the empty languages', async () => {
  const save = `PUT /orgs/${NORTH.id}/status-names/Open`;
  const api = server({ 'GET /me': me({ statusNames: OWN_NAMES }), [save]: () => OWN_NAMES[0] });
  const app = await openApp(`${PAGE}?tab=states`, api);
  expect(await screen.findByText('English: To plan')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Change names of Open' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Names of the state Open' }));
  await app.user.clear(dialog.getByRole('textbox', { name: 'Türkçe' }));
  await app.user.type(dialog.getByRole('textbox', { name: 'Deutsch' }), ' Zu planen ');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(save)).toEqual([{ names: { en: 'To plan', de: 'Zu planen' } }]));
});

test('the list of work shows the own name of a state, and other states keep theirs', async () => {
  const items = [PUMP_CHECK, DRIP].map(workItem);
  const api = server({
    'GET /me': me({ statusNames: OWN_NAMES }),
    [`GET /orgs/${NORTH.id}/work-orders`]: () => ({ items, total: items.length }),
    [`GET /orgs/${NORTH.id}/work-orders/assignees`]: () => ({ items: [], total: 0 }),
  });
  await openApp('/work-orders', api);
  const pump = (await screen.findByRole('link', { name: new RegExp(PUMP_CHECK.title) })).closest('tr');
  expect(pump).toHaveTextContent('To plan');
  expect(screen.getByRole('link', { name: new RegExp(DRIP.title) }).closest('tr')).toHaveTextContent('Cancelled');
});

test('only somebody who manages the organization finds the page in the menu', async () => {
  const name = 'Rules, roles and states';
  const app = await openApp('/menu', server());
  expect(await screen.findAllByRole('link', { name })).not.toHaveLength(0);
  app.unmount();
  await openApp('/menu', server({ 'GET /me': me({ permissions: WHOLE_ORGANIZATION.filter(({ permission }) => permission !== 'ManageOrgSettings') }) }));
  await screen.findByRole('heading', { level: 1 });
  expect(screen.queryAllByRole('link', { name })).toEqual([]);
});
