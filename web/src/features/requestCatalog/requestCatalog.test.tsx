// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf, typeOver } from '../../../test/queries';
import {
  DEFINITIONS, DEVICE, FAULT_TEXT, FAULT_TYPE, form, NEW_ITEM, NO_POWER, onCatalogAdministration, OTHER_FAULT, PLACEMENT, PLACEMENT_ROUTE, POS_DRAFT,
  POS_ITEM, POS_ROUTE, SHELF,
} from '../../../test/requestCatalog';
import { DEPARTMENTS, NIGHT, TEAMS } from '../../../test/teams';
import { REQUEST_CATEGORIES, WATER } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const CATALOG = '/admin/request-catalog';
const SERVICE = `${CATALOG}/${POS_ITEM.id}`;
const DRAFT = `${SERVICE}/draft`;
const SAVE = `PUT ${POS_ROUTE}/draft`;
const RIGHTS = ['ManageCategories', 'ViewLocations', 'ViewTeams'] as const;

const catalog = (more: Record<string, Handler | Reply> = {}) => onCatalogAdministration(new FakeApi({
  'GET /me': account({ permissions: RIGHTS.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;

const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));

async function pick({ user }: App, selector: HTMLElement, option: string) {
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

/** Opens a field in the editor of the draft. */
async function openField({ user }: App, name: string) {
  const fields = within(await screen.findByRole('list', { name: 'Fields of the section' }));
  await user.click(fields.getByRole('button', { name: new RegExp(`^${name}`) }));
  await screen.findByRole('heading', { name: `Field: ${name}` });
}

async function rename({ user }: App, label: string) {
  const input = screen.getByRole('textbox', { name: /^Question or label/ });
  await user.clear(input);
  await user.type(input, label);
}

test('the list shows the state of each service, and its filters go to the server', async () => {
  const server = catalog();
  await openApp(`${CATALOG}?search=pos&state=active&category=${WATER.id}`, server);
  const row = await rowOf(POS_ITEM.title);
  expect(row.getByText('Published, version 1')).toBeInTheDocument();
  expect(row.getByText('Every site')).toBeInTheDocument();
  expect((await rowOf(NEW_ITEM.title)).getByText('Only a draft')).toBeInTheDocument();
  const asked = new URLSearchParams(server.asked(`GET ${DEFINITIONS}`)[0]);
  expect(Object.fromEntries(asked)).toMatchObject({ search: 'pos', active: 'true', categoryId: WATER.id });
});

test('a new service is created and its draft opens', async () => {
  const server = catalog({ [`POST ${DEFINITIONS}`]: () => Response.json(POS_ITEM, { status: 201 }) });
  const app = await openApp(CATALOG, server);
  await press(app, 'New service');
  const dialog = within(await screen.findByRole('dialog', { name: 'New service' }));
  await pick(app, dialog.getByRole('button', { name: /^Category/ }), 'Water');
  await app.user.type(dialog.getByRole('textbox', { name: /^Title/ }), ' POS fault ');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(app.address()).toBe(DRAFT));
  expect(server.sent(`POST ${DEFINITIONS}`)).toEqual([{
    categoryId: WATER.id, title: 'POS fault', description: null, icon: null, position: 0, facilityIds: [], departmentIds: [],
  }]);
});

test('a service is not saved while its order is no number', async () => {
  const save = `PUT ${POS_ROUTE}`;
  const server = catalog({ [save]: () => POS_ITEM });
  const app = await openApp(SERVICE, server);
  await press(app, 'Change settings');
  const dialog = within(await screen.findByRole('dialog'));
  const order = dialog.getByRole('spinbutton', { name: /^Order/ });
  await app.user.clear(order);
  await app.user.type(order, 'first');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(order).toBeInvalid();
  expect(server.sent(save)).toEqual([]);

  await app.user.clear(order);
  await app.user.type(order, '3');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(save)).toMatchObject([{ version: 4, position: 3 }]));
});

test('a draft gets a section and a field, and is saved with its version', async () => {
  const server = catalog({
    [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, definition: { sections: [] }, faults: [{ kind: 'NoFields' }] }),
    [SAVE]: (body) => ({ ...POS_DRAFT, ...(body as object), version: 5 }),
  });
  const app = await openApp(DRAFT, server);
  await press(app, 'Add section');
  await app.user.type(await screen.findByRole('textbox', { name: /^Title of the section/ }), 'Device');
  await pick(app, screen.getByRole('combobox', { name: /^Kind of the new field/ }), 'Number');
  await press(app, 'Add field');
  await app.user.type(await screen.findByRole('textbox', { name: /^Question or label/ }), 'Shelf');
  await app.user.click(screen.getByRole('checkbox', { name: /^Required/ }));
  expect(screen.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
  await press(app, 'Save');
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(server.sent(SAVE)).toMatchObject([{
    version: 4, definition: { sections: [{ title: 'Device', fields: [{ type: 'number', label: 'Shelf', isRequired: true, phase: 'Start' }] }] },
  }]);
  expect(screen.getByRole('button', { name: 'Publish' })).not.toHaveAttribute('aria-disabled');
});

test('a draft is not saved or published while a limit is no number', async () => {
  const server = catalog({
    [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, definition: form('Device', SHELF) }),
    [SAVE]: (body) => ({ ...POS_DRAFT, ...(body as object), version: 5 }),
  });
  const app = await openApp(DRAFT, server);
  await openField(app, SHELF.label ?? '');
  const highest = screen.getByRole<HTMLInputElement>('spinbutton', { name: /^Highest/ });
  const save = screen.getByRole('button', { name: 'Save' });
  const publish = screen.getByRole('button', { name: 'Publish' });
  expect(publish).not.toHaveAttribute('aria-disabled', 'true');
  await typeOver(app.user, highest, 'many');
  await waitFor(() => expect(publish).toHaveAttribute('aria-disabled', 'true'));
  await typeOver(app.user, highest, '20');
  await waitFor(() => expect(save).not.toHaveAttribute('aria-disabled', 'true'));
  await typeOver(app.user, highest, 'many');
  await waitFor(() => expect(save).toHaveAttribute('aria-disabled', 'true'));
  expect(highest).toBeInvalid();
  await app.user.click(save);
  expect(server.sent(SAVE)).toEqual([]);

  await typeOver(app.user, highest, '21');
  await waitFor(() => expect(save).not.toHaveAttribute('aria-disabled', 'true'));
  await app.user.click(save);
  await waitFor(() => expect(server.sent(SAVE)).toMatchObject([{ definition: { sections: [{ fields: [{ maximum: 21 }] }] } }]));
});

test('a condition asks for an earlier answer', async () => {
  const definition = form('Device', DEVICE, FAULT_TYPE, { ...FAULT_TEXT, visibleWhen: null });
  const server = catalog({
    [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, definition }),
    [SAVE]: (body) => ({ ...POS_DRAFT, ...(body as object), version: 5 }),
  });
  const app = await openApp(DRAFT, server);
  await openField(app, FAULT_TEXT.label);
  const shown = within(screen.getByRole('group', { name: 'Shown when' }));
  await app.user.click(shown.getByRole('button', { name: 'Add condition' }));
  await pick(app, shown.getByRole('combobox', { name: /^Earlier field/ }), FAULT_TYPE.label);
  await pick(app, shown.getByRole('combobox', { name: /^Condition/ }), 'has the option');
  await pick(app, shown.getByRole('combobox', { name: /^Option/ }), OTHER_FAULT.label);
  await press(app, 'Save');
  await waitFor(() => expect(server.sent(SAVE)).toHaveLength(1));
  expect(server.sent(SAVE)).toMatchObject([{
    definition: { sections: [{ fields: [{}, {}, { visibleWhen: { type: 'option', fieldId: FAULT_TYPE.id, optionId: OTHER_FAULT.id } }] }] },
  }]);
});

test('removing a field that a condition asks for is questioned first', async () => {
  const app = await openApp(DRAFT, catalog());
  await openField(app, FAULT_TYPE.label);
  await press(app, 'Remove field');
  const question = within(await screen.findByRole('alertdialog', { name: `Remove “${FAULT_TYPE.label}”?` }));
  expect(question.getByText(new RegExp(FAULT_TEXT.label.replace('?', '\\?')))).toBeInTheDocument();
  await app.user.click(question.getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: new RegExp(`^${FAULT_TYPE.label}`) })).toBeNull());
});

test('a form that refers to a person or a file says that a request cannot do that', async () => {
  const faults = [{ kind: 'UnknownPerson', fieldId: FAULT_TYPE.id }, { kind: 'FileNotStored', fieldId: FAULT_TEXT.id }];
  await openApp(DRAFT, catalog({ [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, faults }) }));
  const list = within(await screen.findByRole('list', { name: 'Faults' }));
  expect(list.getAllByText('A form for requests cannot refer to a file, a person or an asset.')).toHaveLength(2);
});

test('a fault leads to its place and keeps the draft from being published', async () => {
  const faults = [{ kind: 'NoOptions', fieldId: FAULT_TYPE.id }];
  const app = await openApp(DRAFT, catalog({ [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, faults }) }));
  const list = within(await screen.findByRole('list', { name: 'Faults' }));
  expect(screen.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
  await app.user.click(list.getByRole('button', { name: new RegExp(`^${FAULT_TYPE.label}`) }));
  await waitFor(() => expect(screen.getByRole('heading', { name: `Field: ${FAULT_TYPE.label}` })).toHaveFocus());
  expect(screen.getAllByText('A choice needs options.').length).toBeGreaterThan(1);
});

test('of two people who edit at once the second one sees the difference and loses nothing', async () => {
  const theirs = { ...POS_DRAFT, version: 7, definition: form('Device', { ...DEVICE, label: 'Serial number' }) };
  const server = catalog();
  const app = await openApp(DRAFT, server);
  await openField(app, DEVICE.label);
  await rename(app, 'Number on the back');
  server.on({ [SAVE]: () => problem(409, 'version.conflict'), [`GET ${POS_ROUTE}/draft`]: () => theirs });
  await press(app, 'Save');
  const dialog = within(await screen.findByRole('dialog', { name: 'Somebody else has saved this draft' }));
  const differences = within(dialog.getByRole('list', { name: 'Differences' }));
  expect(differences.getByText('Number on the back')).toBeInTheDocument();
  expect(differences.getByText(FAULT_TYPE.label)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Go on editing' }));
  expect(screen.getByRole('textbox', { name: /^Question or label/ })).toHaveValue('Number on the back');

  await press(app, 'Save');
  const again = within(await screen.findByRole('dialog', { name: 'Somebody else has saved this draft' }));
  server.on({ [SAVE]: (body) => ({ ...POS_DRAFT, ...(body as object), version: 8 }) });
  await app.user.click(again.getByRole('button', { name: 'Overwrite with my draft' }));
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(server.sent(SAVE).at(-1)).toMatchObject({ version: 7, definition: { sections: [{ fields: [{ label: 'Number on the back' }, {}, {}, {}] }] } });
});

test('a conflict that only the settings have caused is solved without a question', async () => {
  const server = catalog();
  const app = await openApp(DRAFT, server);
  await openField(app, DEVICE.label);
  await rename(app, 'Number on the back');
  server.on({
    [`GET ${POS_ROUTE}/draft`]: () => ({ ...POS_DRAFT, version: 5 }),
    [SAVE]: (body) => ((body as { version: number }).version === 5 ? { ...POS_DRAFT, ...(body as object), version: 6 } : problem(409, 'version.conflict')),
  });
  await press(app, 'Save');
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('what is typed while a newer draft arrives after a refused publication stays', async () => {
  let arrive = () => {};
  const late = new Promise<void>((resolve) => {
    arrive = resolve;
  });
  const server = catalog({ [`POST ${POS_ROUTE}/publish`]: () => problem(409, 'version.conflict') });
  const app = await openApp(DRAFT, server);
  await openField(app, DEVICE.label);
  server.on({
    [`GET ${POS_ROUTE}/draft`]: async () => {
      await late;
      return { ...POS_DRAFT, definition: form('Device', FAULT_TYPE), version: 7 };
    },
  });
  await press(app, 'Publish');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(server.asked(`GET ${POS_ROUTE}/draft`).length).toBeGreaterThan(1));
  await rename(app, 'Number on the back');
  arrive();
  const dialog = within(await screen.findByRole('dialog', { name: 'Somebody else has saved this draft' }));
  await app.user.click(dialog.getByRole('button', { name: 'Go on editing' }));
  expect(screen.getByRole('textbox', { name: /^Question or label/ })).toHaveValue('Number on the back');
});

test('leaving a draft with unsaved text asks first', async () => {
  const app = await openApp(DRAFT, catalog());
  await openField(app, DEVICE.label);
  await rename(app, 'Other');
  await app.user.click(screen.getByRole('link', { name: 'Back to the service' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Leave without saving?' }));
  await app.user.click(question.getByRole('button', { name: 'Cancel' }));
  expect(app.address()).toBe(DRAFT);
  expect(screen.getByRole('textbox', { name: /^Question or label/ })).toHaveValue('Other');
});

test('a service is published and archived after a question', async () => {
  let item = POS_ITEM;
  const server = catalog({
    [`GET ${POS_ROUTE}`]: () => item,
    [`POST ${POS_ROUTE}/publish`]: () => {
      item = { ...item, publishedNumber: 2, version: 5 };
      return item;
    },
    [`POST ${POS_ROUTE}/archive`]: () => {
      item = { ...item, isActive: false, version: 6 };
      return item;
    },
  });
  const app = await openApp(SERVICE, server);
  await waitFor(() => expect(screen.getByRole('button', { name: 'Publish' })).not.toHaveAttribute('aria-disabled'));
  await press(app, 'Publish');
  await app.user.click(within(await screen.findByRole('alertdialog', { name: `Publish ${POS_ITEM.title}?` })).getByRole('button', { name: 'Publish' }));
  expect(await screen.findByText('The new version is published.')).toBeInTheDocument();
  expect(await screen.findByText('Published, version 2')).toBeInTheDocument();

  await press(app, 'Archive');
  await app.user.click(within(await screen.findByRole('alertdialog', { name: `Archive ${POS_ITEM.title}?` })).getByRole('button', { name: 'Archive' }));
  expect(await screen.findByText('The service is archived.')).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Bring back' })).toBeInTheDocument();
  expect(server.sent(`POST ${POS_ROUTE}/publish`)).toEqual([{ version: 4 }]);
  expect(server.sent(`POST ${POS_ROUTE}/archive`)).toEqual([{ version: 5 }]);
});

test('a published version is read with every field', async () => {
  const app = await openApp(SERVICE, catalog());
  const versions = within(await screen.findByRole('list', { name: 'Published versions' }));
  await app.user.click(versions.getByRole('button', { name: /^Version 1/ }));
  const dialog = within(await screen.findByRole('dialog', { name: /^Version 1/ }));
  expect(await dialog.findByRole('textbox', { name: /^What happens\?/ })).toBeInTheDocument();
});

test('the preview asks the server for a role at a site and shows what it says', async () => {
  const route = `POST ${POS_ROUTE}/draft/preview`;
  const server = catalog();
  const app = await openApp(`${SERVICE}/preview`, server);
  expect(await screen.findByText('With this choice the portal offers the service.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /^Device number/ })).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^What happens\?/ })).toBeNull();
  expect(server.sent(route)).toEqual([{ facilityId: SITE.id, role: 'Requester', departmentId: null, answers: [] }]);

  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await waitFor(() => expect(server.sent(route).at(-1)).toMatchObject({ answers: [{ fieldId: FAULT_TYPE.id, optionIds: [NO_POWER.id] }] }));
  await pick(app, screen.getByRole('combobox', { name: /^Role/ }), 'Technician');
  await waitFor(() => expect(server.sent(route).at(-1)).toMatchObject({ role: 'Technician' }));
  await press(app, 'Check the answers');
  expect(await screen.findByText(/still needs? a correct answer\./)).toBeInTheDocument();
});

test('the preview says that there is no site, and that the sites could not be read', async () => {
  const server = catalog({ [`GET ${ORG}/locations/tree`]: () => [] });
  const app = await openApp(`${SERVICE}/preview`, server);
  expect(await screen.findByText('There is no place to try it at')).toBeInTheDocument();
  app.unmount();
  await openApp(`${SERVICE}/preview`, catalog({ [`GET ${ORG}/locations/tree`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('the preview can be tried as a purchaser', async () => {
  const server = catalog();
  const app = await openApp(`${SERVICE}/preview`, server);
  await pick(app, await screen.findByRole('combobox', { name: /^Role/ }), 'Purchaser');
  await waitFor(() => expect(server.sent(`POST ${POS_ROUTE}/draft/preview`).at(-1)).toMatchObject({ facilityId: SITE.id, role: 'Purchaser' }));
});

test('making a category confidential names its teams, warns, and asks once more', async () => {
  const save = `PUT ${PLACEMENT_ROUTE}`;
  const server = catalog({ [save]: () => ({ ...PLACEMENT, isSensitive: true, teamIds: [NIGHT.id], version: 2 }) });
  const app = await openApp(`${CATALOG}?tab=categories`, server);
  await press(app, 'Placement of Water');
  const dialog = within(await screen.findByRole('dialog', { name: 'Placement of Water' }));
  await app.user.click(await dialog.findByRole('checkbox', { name: /^This category is confidential/ }));
  expect(dialog.getByText('A confidential category stays confidential. This cannot be undone.')).toBeInTheDocument();
  expect(dialog.getByText(/^Only the members .* Administrators and planners are shut out too/)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getAllByText('Choose at least one team.').length).toBeGreaterThan(0));
  expect(server.sent(save)).toEqual([]);

  await pick(app, dialog.getByRole('combobox', { name: /^Teams in Main site/ }), NIGHT.name);
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Make Water confidential?' }));
  expect(question.getByText(/This cannot be undone\./)).toBeInTheDocument();
  await app.user.click(question.getByRole('button', { name: 'Make confidential for good' }));
  await waitFor(() => expect(server.sent(save)).toMatchObject([{ version: 1, isSensitive: true, teamIds: [NIGHT.id] }]));
});

test('a confidential category cannot be opened again', async () => {
  const app = await openApp(`${CATALOG}?tab=categories`, catalog({ [`GET ${PLACEMENT_ROUTE}`]: () => ({ ...PLACEMENT, isSensitive: true, teamIds: [NIGHT.id] }) }));
  await press(app, 'Placement of Water');
  expect(await screen.findByRole('checkbox', { name: /^This category is confidential/ })).toHaveAttribute('aria-disabled', 'true');
});

test('the place of a category is not saved while its order is no number', async () => {
  const save = `PUT ${PLACEMENT_ROUTE}`;
  const server = catalog({ [save]: () => ({ ...PLACEMENT, position: 3, version: 2 }) });
  const app = await openApp(`${CATALOG}?tab=categories`, server);
  await press(app, 'Placement of Water');
  const dialog = within(await screen.findByRole('dialog', { name: 'Placement of Water' }));
  const order = await dialog.findByRole('spinbutton', { name: /^Order/ });
  await app.user.clear(order);
  await app.user.type(order, 'first');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(order).toBeInvalid();
  expect(server.sent(save)).toEqual([]);

  await app.user.clear(order);
  await app.user.type(order, '3');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(save)).toMatchObject([{ version: 1, position: 3 }]));
});

test('a person who may only read sees no button that changes something in the catalog', async () => {
  await openApp(CATALOG, catalog({ 'GET /me': account({ permissions: [{ permission: 'ViewLocations', facilityIds: null }] }) }));
  expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'New service' })).toBeNull();
});

test('a refused publication is told on the page', async () => {
  const app = await openApp(SERVICE, catalog({ [`POST ${POS_ROUTE}/publish`]: () => problem(409, 'request_definition.faulty') }));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Publish' })).not.toHaveAttribute('aria-disabled'));
  await press(app, 'Publish');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  await expectAlert('The form still has faults.');
});
