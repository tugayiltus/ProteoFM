// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { ADA, BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { typeOver } from '../../../test/queries';
import { FAULT_TYPE, NO_POWER, onCatalogAdministration, POS_ITEM } from '../../../test/requestCatalog';
import { DRAFT_RULES, EMPTY_RULE, onRouting, POWER_RULE, ROUTING, WATER_RULE } from '../../../test/requestRouting';
import { DEPARTMENTS, NIGHT, TEAMS } from '../../../test/teams';
import { WATER } from '../../../test/workCatalog';
import type { components } from '../../api/schema';

const PAGE = '/admin/request-routing';
const SAVE = `PUT ${ROUTING}`;
const PUBLISH = `POST ${ROUTING}/publish`;
const PREVIEW = `POST ${ROUTING}/preview`;
type Rules = components['schemas']['RoutingRule'][];
type App = Awaited<ReturnType<typeof openApp>>;

const server = (more: Record<string, Handler | Reply> = {}) => onRouting(onCatalogAdministration(new FakeApi({
  'GET /me': administrator({ permissions: WHOLE_ORGANIZATION }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
}))).on({
  [SAVE]: (body) => ({ ...DRAFT_RULES, ...(body as object), version: DRAFT_RULES.version + 1 }),
  ...more,
});

const list = async () => within(await screen.findByRole('list', { name: 'Rules in their order' }));
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));

/** Opens a rule of the list. */
async function choose({ user }: App, name: string) {
  await user.click((await list()).getByRole('button', { name: new RegExp(`^${name}`) }));
  return within(await screen.findByRole('group', { name }));
}

test('the rules stand in their order, and one of them shows everything that it says', async () => {
  const app = await openApp(PAGE, server({ [`GET ${ROUTING}`]: () => ({ ...DRAFT_RULES, rules: [EMPTY_RULE, WATER_RULE, POWER_RULE] }) }));
  const names = (await list()).getAllByRole('listitem').map(({ textContent }) => textContent ?? '');
  expect(names.map((text) => DRAFT_RULES.rules.findIndex(({ name }) => text.includes(name)))).toEqual([0, 1, 2]);
  const rule = await choose(app, POWER_RULE.name);
  expect(rule.getByRole('textbox', { name: /^Name of the rule/ })).toHaveValue(POWER_RULE.name);
  expect(await rule.findByRole('combobox', { name: new RegExp(`^${FAULT_TYPE.label}`) })).toHaveTextContent(NO_POWER.label);
  expect(rule.getByRole('spinbutton', { name: /^Estimated time/ })).toHaveValue('45');
  expect(rule.getByRole('list', { name: 'Order of the approvals' })).toHaveTextContent(new RegExp(`${ADA.displayName}.*${BORA.displayName}`));
});

test('a new rule is saved with its name and shares the last place until it is moved', async () => {
  const api = server();
  const app = await openApp(PAGE, api);
  await press(app, 'Add a rule');
  await app.user.type(screen.getByRole('textbox', { name: /^Name of the rule/ }), 'Lifts');
  await press(app, 'Save');
  expect(await screen.findByText('The rules are saved. They count once they are published.')).toBeInTheDocument();
  expect(api.sent(SAVE)).toMatchObject([{ version: 7, rules: [{}, {}, { order: 3 }, { name: 'Lifts', order: 3 }] }]);
});

test('the order changes with the keyboard', async () => {
  const api = server();
  const app = await openApp(PAGE, api);
  const handle = (await list()).getByRole('button', { name: new RegExp(`^Reorder ${WATER_RULE.name}`) });
  handle.focus();
  await app.user.keyboard(' ');
  await app.user.keyboard('{ArrowUp}');
  expect(await screen.findByText(new RegExp(`^${WATER_RULE.name}, position 1 of 3`))).toBeInTheDocument();
  await app.user.keyboard('{Escape}');
  await press(app, 'Save');
  await waitFor(() => expect(api.sent(SAVE)).toHaveLength(1));
  const [{ rules }] = api.sent(SAVE) as [{ rules: Rules }];
  expect(rules.map(({ name, order }) => [name, order])).toEqual([[WATER_RULE.name, 1], [POWER_RULE.name, 2], [EMPTY_RULE.name, 3]]);
});

test('a fault stands at its rule and at its field', async () => {
  const app = await openApp(PAGE, server({
    [PUBLISH]: () => problem(400, 'validation.failed', { errors: { [`rules.${POWER_RULE.id}.approvers`]: ['not_supported'] } }),
  }));
  await press(app, 'Publish the rules');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish the rules' }));
  await waitFor(async () => expect((await list()).getByRole('button', { name: new RegExp(`^${POWER_RULE.name}`) }).closest('li')).toHaveTextContent('Fault'));
  const rule = await choose(app, POWER_RULE.name);
  expect(rule.getByText(/^Check the approvers/)).toBeInTheDocument();
});

test('a contradiction names both rules and leads to them', async () => {
  const app = await openApp(PAGE, server({
    [PUBLISH]: () => problem(409, 'request_routing.contradiction', {
      errors: { [`rules.${POWER_RULE.id}`]: ['not_supported'], [`rules.${WATER_RULE.id}`]: ['not_supported'] },
    }),
  }));
  await press(app, 'Publish the rules');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish the rules' }));
  const both = within(await screen.findByRole('list', { name: /^These two rules fit the same requests/ }));
  expect(both.getAllByRole('listitem')).toHaveLength(2);
  expect(both.getByRole('button', { name: POWER_RULE.name })).toBeInTheDocument();
  await app.user.click(both.getByRole('button', { name: WATER_RULE.name }));
  await waitFor(() => expect(screen.getByRole('heading', { name: WATER_RULE.name })).toHaveFocus());
});

test('a newer version of somebody else keeps what was typed', async () => {
  const theirs = { ...DRAFT_RULES, rules: [POWER_RULE, { ...WATER_RULE, name: 'Water at night' }], version: 9 };
  const api = server();
  const app = await openApp(PAGE, api);
  const rule = await choose(app, WATER_RULE.name);
  await app.user.type(rule.getByRole('textbox', { name: /^Name of the rule/ }), ' and heat');
  api.on({ [SAVE]: () => problem(409, 'version.conflict'), [`GET ${ROUTING}`]: () => theirs });
  await press(app, 'Save');
  const dialog = within(await screen.findByRole('dialog', { name: 'Somebody else has saved these rules' }));
  expect(dialog.getAllByRole('listitem')).toHaveLength(2);
  await app.user.click(dialog.getByRole('button', { name: 'Go on editing' }));
  expect(screen.getByRole('textbox', { name: /^Name of the rule/ })).toHaveValue(`${WATER_RULE.name} and heat`);
  expect(api.sent(SAVE)).toHaveLength(1);
});

test('a second change is saved although somebody has published the first one', async () => {
  const api = server();
  const app = await openApp(PAGE, api);
  const rule = await choose(app, WATER_RULE.name);
  const name = rule.getByRole('textbox', { name: /^Name of the rule/ });
  await app.user.type(name, ' one');
  await press(app, 'Save');
  expect(await screen.findByText('The rules are saved. They count once they are published.')).toBeInTheDocument();
  const [first] = api.sent(SAVE) as { rules: Rules }[];
  const published = { ...DRAFT_RULES, rules: first?.rules ?? [], version: 9, publishedNumber: 3 };
  api.on({
    [SAVE]: (body) => ((body as { version: number }).version === 9 ? { ...published, ...(body as object), version: 10 } : problem(409, 'version.conflict')),
    [`GET ${ROUTING}`]: () => published,
  });
  await app.user.type(name, ' two');
  await press(app, 'Save');
  await waitFor(() => expect(api.sent(SAVE).at(-1)).toMatchObject({ version: 9, rules: [{}, { name: `${WATER_RULE.name} one two` }, {}] }));
  expect(await screen.findByText('The rules are saved. They count once they are published.')).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('the estimated time and the time of an approver can be taken away again', async () => {
  const api = server();
  const app = await openApp(PAGE, api);
  const rule = await choose(app, POWER_RULE.name);
  await app.user.clear(rule.getByRole('spinbutton', { name: /^Estimated time/ }));
  await app.user.tab();
  await app.user.clear(rule.getByRole('spinbutton', { name: new RegExp(ADA.displayName) }));
  await app.user.tab();
  await press(app, 'Save');
  await waitFor(() => expect(api.sent(SAVE)).toMatchObject([{
    rules: [{ result: { estimateMinutes: null, approvers: [{ allowedMinutes: null }, { allowedMinutes: null }] } }, {}, {}],
  }]));
});

test('no rule is saved while a time is no number', async () => {
  const api = server();
  const app = await openApp(PAGE, api);
  const rule = await choose(app, POWER_RULE.name);
  const estimate = rule.getByRole<HTMLInputElement>('spinbutton', { name: /^Estimated time/ });
  const save = screen.getByRole('button', { name: 'Save' });
  await typeOver(app.user, estimate, '50');
  await waitFor(() => expect(save).not.toHaveAttribute('aria-disabled', 'true'));
  await typeOver(app.user, estimate, 'long');
  await waitFor(() => expect(save).toHaveAttribute('aria-disabled', 'true'));
  expect(estimate).toBeInvalid();
  await app.user.click(save);
  expect(api.sent(SAVE)).toEqual([]);

  await typeOver(app.user, estimate, '55');
  await waitFor(() => expect(save).not.toHaveAttribute('aria-disabled', 'true'));
  await app.user.click(save);
  await waitFor(() => expect(api.sent(SAVE)).toMatchObject([{ rules: [{ result: { estimateMinutes: 55 } }, {}, {}] }]));
});

test('a list of names that cannot be read is told', async () => {
  await openApp(PAGE, server({ [`GET /orgs/${NORTH.id}/teams`]: () => problem(403, 'unknown') }));
  await expectAlert('The request has failed. Try again.');
});

test('a published version is only read', async () => {
  const app = await openApp(`${PAGE}/versions/2`, server());
  await app.user.click((await list()).getByRole('button', { name: new RegExp(`^${POWER_RULE.name}`) }));
  expect(await screen.findByText(NIGHT.name)).toBeInTheDocument();
  expect(await screen.findByText('Has 60 minutes to decide')).toBeInTheDocument();
  expect(screen.queryByRole('textbox')).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add a rule' })).toBeNull();
});

async function pick({ user }: App, field: RegExp, option: string, role: 'button' | 'combobox' = 'button') {
  await user.click(await screen.findByRole(role, { name: field }));
  await user.click(await screen.findByRole('option', { name: option, hidden: true }));
}

test('the preview says which rule decides, why, and who has to agree', async () => {
  const api = server();
  const app = await openApp(`${PAGE}/preview`, api);
  await pick(app, /^Site/, SITE.name);
  await pick(app, /^Category/, WATER.name);
  await pick(app, /^Service/, POS_ITEM.title);
  await pick(app, new RegExp(`^${FAULT_TYPE.label}`), NO_POWER.label, 'combobox');
  expect(await screen.findByRole('heading', { name: POWER_RULE.name })).toBeInTheDocument();
  expect(screen.getByText(/^All its 4 conditions fit/)).toBeInTheDocument();
  expect(await screen.findByText(ADA.displayName)).toBeInTheDocument();
  expect(api.sent(PREVIEW).at(-1)).toMatchObject({
    number: null, facilityId: SITE.id, categoryId: WATER.id, definitionId: POS_ITEM.id, answers: [{ fieldId: FAULT_TYPE.id, optionIds: [NO_POWER.id] }],
  });
  expect(api.calls.filter(({ route }) => !route.startsWith('GET') && route !== PREVIEW)).toEqual([]);
});

test('the preview says when no rule fits', async () => {
  const app = await openApp(`${PAGE}/preview`, server({ [PREVIEW]: () => ({ rule: null }) }));
  await pick(app, /^Site/, SITE.name);
  await pick(app, /^Category/, WATER.name);
  expect(await screen.findByText('No rule fits. The request waits for a planner.')).toBeInTheDocument();
});
