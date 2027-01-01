// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FOR_ALL, FOR_SITE, RULE_SETS } from '../../../test/escalations';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { BORA } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { NIGHT, TEAMS } from '../../../test/teams';
import { readPercent } from './escalations';

const LIST = `/orgs/${NORTH.id}/escalation-rule-sets`;
const PAGE = '/admin/escalations';
const ALL = 'Whole organization';
const none = () => ({ items: [], total: 0 });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${LIST}`]: () => ({ items: RULE_SETS, total: RULE_SETS.length }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  ...more,
});

async function choose(user: UserEvent, name: string, action: string) {
  const trigger = (await rowOf(name)).getByRole('button', { name: `Actions for ${name}` });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
}

async function openNew(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: 'Add rules' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add rules' }));
  return {
    percent: (level: number) => dialog.getByRole('spinbutton', { name: new RegExp(`^Level ${level}: percent of the time`) }),
    recipient: (name: string) => dialog.getByRole('checkbox', { name }),
    save: () => user.click(dialog.getByRole('button', { name: 'Save' })),
  };
}

test.each([
  ['1', 1], [' 80 ', 80], ['1000', 1000], ['1001', undefined], ['0', undefined], ['', undefined], ['-5', undefined], ['1.5', undefined], ['1e2', undefined],
])('the percentage "%s" is read', (text, expected) => {
  expect(readPercent(text)).toBe(expected);
});

test('the list shows scope and levels, and tells that running work keeps its rules', async () => {
  await openApp(PAGE, server());
  const all = await rowOf(ALL);
  expect(all.getByText('Level 1: at 80% to Assigned person')).toBeInTheDocument();
  expect(all.getByText(/^Level 2: at 100% to Planner, /)).toBeInTheDocument();
  expect((await rowOf(SITE.name)).getByText('Level 1: at 150% to Organization administrator')).toBeInTheDocument();
  expect(screen.getByText(/Work that is already running keeps its rules/)).toBeInTheDocument();
});

test('wrong levels are told before anything is sent, then the rules are added', async () => {
  const add = `POST ${LIST}`;
  const api = server({ [`GET ${LIST}`]: none, [add]: () => FOR_ALL });
  const app = await openApp(PAGE, api);
  const form = await openNew(app.user);
  await form.save();
  await waitFor(() => expect(form.percent(1)).toBeInvalid());

  // Without a recipient.
  await app.user.type(form.percent(1), '80');
  await form.save();
  await waitFor(() => expect(form.percent(1)).toBeInvalid());

  // Not higher than the level before.
  await app.user.click(form.recipient('Level 1: Assigned person'));
  await app.user.type(form.percent(2), '80');
  await app.user.click(form.recipient('Level 2: Planner'));
  await form.save();
  await waitFor(() => expect(form.percent(2)).toBeInvalid());
  expect(form.percent(1)).toBeValid();

  // A gap: the third level without the second.
  await app.user.clear(form.percent(2));
  await app.user.click(form.recipient('Level 2: Planner'));
  await app.user.type(form.percent(3), '120');
  await app.user.click(form.recipient('Level 3: Planner'));
  await form.save();
  await waitFor(() => expect(form.percent(2)).toBeInvalid());
  expect(form.percent(2)).toHaveAccessibleDescription(/^Fill in this field\./);
  expect(api.sent(add)).toEqual([]);

  await app.user.type(form.percent(2), '100');
  await app.user.click(form.recipient('Level 2: Planner'));
  await form.save();
  await waitFor(() => expect(api.sent(add)).toEqual([{
    facilityId: null,
    levels: [{ percent: 80, recipients: ['Assignee'] }, { percent: 100, recipients: ['Planner'] }, { percent: 120, recipients: ['Planner'] }],
  }]));
});

test('rules are changed with their version, and their scope stays', async () => {
  const change = `PUT ${LIST}/${FOR_SITE.id}`;
  const api = server({ [change]: () => FOR_SITE });
  const app = await openApp(PAGE, api);
  await choose(app.user, SITE.name, 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: `Edit rules for ${SITE.name}` }));
  expect(dialog.queryByRole('combobox', { name: /Applies to/ })).not.toBeInTheDocument();
  expect(dialog.queryByText('Applies to')).not.toBeInTheDocument();
  await app.user.click(dialog.getByRole('checkbox', { name: 'Level 1: Planner' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(change)).toEqual([{ version: 5, levels: [{ percent: 150, recipients: ['Planner', 'OrgAdmin'] }] }]));
});

test('rules that somebody else added meanwhile are told', async () => {
  const api = server({ [`GET ${LIST}`]: none, [`POST ${LIST}`]: () => problem(409, 'escalation_rule_set.exists') });
  const app = await openApp(PAGE, api);
  const form = await openNew(app.user);
  await app.user.type(form.percent(1), '80');
  await app.user.click(form.recipient('Level 1: Planner'));
  await form.save();
  await expectAlert('There are already rules for this scope.');
});

test('rules are deleted with their version, only after a question', async () => {
  const remove = `DELETE ${LIST}/${FOR_ALL.id}`;
  const api = server({ [remove]: () => new Response(null, { status: 204 }) });
  const app = await openApp(PAGE, api);
  await choose(app.user, ALL, 'Delete');
  const question = within(await screen.findByRole('alertdialog', { name: `Delete the rules for ${ALL}?` }));
  expect(api.asked(remove)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Delete' }));
  await waitFor(() => expect(api.asked(remove)).toEqual(['version=2']));
});

test('the refusal of a delete goes away when something else is opened', async () => {
  const api = server({ [`DELETE ${LIST}/${FOR_ALL.id}`]: () => problem(409, 'version.conflict') });
  const app = await openApp(PAGE, api);
  await choose(app.user, ALL, 'Delete');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete' }));
  await expectAlert('Someone else has changed this in the meantime.');
  await choose(app.user, SITE.name, 'Edit');
  await screen.findByRole('dialog', { name: `Edit rules for ${SITE.name}` });
  expect(alertText()).toBe('');
});

test('nothing can be added when every scope has rules', async () => {
  const sites = TREE.filter(({ kind, isActive }) => kind === 'Facility' && isActive);
  const items = [FOR_ALL, ...sites.map(({ id }) => ({ ...FOR_SITE, id, facilityId: id }))];
  await openApp(PAGE, server({ [`GET ${LIST}`]: () => ({ items, total: items.length }) }));
  await rowOf(ALL);
  expect(screen.getByRole('button', { name: 'Add rules' })).toHaveAttribute('aria-disabled', 'true');
});

const TO_TEAM = { teamId: NIGHT.id, assigneeId: null };
const TO_PERSON = { teamId: null, assigneeId: BORA.id };
const targets = {
  [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: [BORA], total: 1 }),
};

async function chooseIn(user: UserEvent, selector: HTMLElement, option: string) {
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

test('the list says to whom a level hands the work over', async () => {
  const levels = [{ percent: 80, recipients: ['Planner'], handover: TO_TEAM }, { percent: 100, recipients: ['Planner'], handover: TO_PERSON }];
  await openApp(PAGE, server({ ...targets, [`GET ${LIST}`]: () => ({ items: [{ ...FOR_ALL, levels }], total: 1 }) }));
  const all = await rowOf(ALL);
  expect(await all.findByText(`Level 1: then hands the work over to ${NIGHT.name}`)).toBeInTheDocument();
  expect(await all.findByText(`Level 2: then hands the work over to ${BORA.displayName}`)).toBeInTheDocument();
});

test('one level gives the work to a team and another one to a person', async () => {
  const change = `PUT ${LIST}/${FOR_ALL.id}`;
  const api = server({ ...targets, [change]: () => FOR_ALL });
  const { user } = await openApp(PAGE, api);
  await choose(user, ALL, 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: `Edit rules for ${ALL}` }));
  await chooseIn(user, dialog.getByRole('combobox', { name: /^Level 1: hand the work over to/ }), 'A team');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  const team = dialog.getByRole('button', { name: /^Level 1: team/ });
  await waitFor(() => expect(team).toHaveAccessibleDescription(/Fill in this field/));
  expect(api.sent(change)).toEqual([]);
  await chooseIn(user, team, NIGHT.name);
  // A team that is closed cannot get work.
  expect(listOf(team).queryByRole('option', { name: 'Lifts', hidden: true })).not.toBeInTheDocument();
  await chooseIn(user, dialog.getByRole('combobox', { name: /^Level 2: hand the work over to/ }), 'A person');
  await user.click(await dialog.findByRole('button', { name: `Choose ${BORA.displayName}` }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(change)).toEqual([{
    version: FOR_ALL.version,
    levels: [{ ...FOR_ALL.levels[0], handover: TO_TEAM }, { ...FOR_ALL.levels[1], handover: TO_PERSON }],
  }]));
});

test('a target stays when only a percentage changes', async () => {
  const kept = { ...FOR_SITE, levels: [{ percent: 150, recipients: ['OrgAdmin'], handover: TO_TEAM }] };
  const change = `PUT ${LIST}/${FOR_SITE.id}`;
  const api = server({ ...targets, [`GET ${LIST}`]: () => ({ items: [kept], total: 1 }), [change]: () => kept });
  const { user } = await openApp(PAGE, api);
  await choose(user, SITE.name, 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: `Edit rules for ${SITE.name}` }));
  const percent = dialog.getByRole('spinbutton', { name: /^Level 1: percent of the time/ });
  await user.clear(percent);
  await user.type(percent, '120');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(change)).toEqual([{ version: 5, levels: [{ percent: 120, recipients: ['OrgAdmin'], handover: TO_TEAM }] }]));
});
