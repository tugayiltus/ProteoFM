// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import { CLEANING, CLOSURE_CODES, HEATING, INSPECTION, NO_FAULT, REPAIRED, REQUEST_CATEGORIES, WATER, WORK_TYPES } from '../../../test/workCatalog';

const CATEGORIES = `/orgs/${NORTH.id}/request-categories`;
const CODES = `/orgs/${NORTH.id}/closure-codes`;
const TYPES = `/orgs/${NORTH.id}/work-types`;

const catalogs = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${CATEGORIES}`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  [`GET ${CODES}`]: () => ({ items: CLOSURE_CODES, total: CLOSURE_CODES.length }),
  [`GET ${TYPES}`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  ...more,
});

test('the request categories show their priority and the filter goes to the server', async () => {
  const server = catalogs();
  await openApp('/admin/request-categories?state=active&search=wa', server);
  expect((await rowOf('Water')).getByText('Very high')).toBeInTheDocument();
  expect((await rowOf('Water')).getByText('Photo, Closure code, At least 15 min')).toBeInTheDocument();
  expect((await rowOf('Heating')).getByText('Nothing')).toBeInTheDocument();
  expect((await rowOf('Heating')).getByText('Inactive')).toBeInTheDocument();
  expect(server.asked(`GET ${CATEGORIES}`)).toEqual(['search=wa&active=true&page=1&pageSize=25']);
});

test('a request category is added with a priority, and a name in use is told', async () => {
  const server = catalogs({ [`POST ${CATEGORIES}`]: () => problem(409, 'request_category.name_taken') });
  const app = await openApp('/admin/request-categories', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a category' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a category' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' Water ');
  const priority = dialog.getByRole('combobox', { name: /Priority/ });
  await app.user.click(priority);
  await app.user.click(await listOf(priority).findByRole('option', { name: 'High', hidden: true }));
  await app.user.click(dialog.getByRole('checkbox', { name: 'Closure code' }));
  await app.user.type(dialog.getByRole('spinbutton', { name: /Least recorded time/ }), '20');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This name is already in use.');
  expect(server.sent(`POST ${CATEGORIES}`)).toEqual([
    { name: 'Water', priority: 'High', requiresPhoto: false, requiresClosureCode: true, leastMinutes: 20 },
  ]);
});

test('a request category is changed with the version that the person saw, and an inactive one is activated', async () => {
  const change = `PUT ${CATEGORIES}/${WATER.id}`;
  const activate = `POST ${CATEGORIES}/${HEATING.id}/activate`;
  const server = catalogs({ [change]: () => WATER, [activate]: () => HEATING });
  const app = await openApp('/admin/request-categories', server);
  await chooseAction(app.user, 'Water', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Water' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' 2');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([
    { version: 1, name: 'Water 2', priority: 'VeryHigh', requiresPhoto: true, requiresClosureCode: true, leastMinutes: 15 },
  ]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Edit Water' })).not.toBeInTheDocument());
  await chooseAction(app.user, 'Heating', 'Activate');
  await waitFor(() => expect(server.sent(activate)).toEqual([{ version: 2 }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
});

test('a closure code is added, and a name in use is told', async () => {
  const server = catalogs({ [`POST ${CODES}`]: () => problem(409, 'closure_code.name_taken') });
  const app = await openApp('/admin/closure-codes', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a closure code' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a closure code' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' Repaired ');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This name is already in use.');
  expect(server.sent(`POST ${CODES}`)).toEqual([{ name: 'Repaired' }]);
});

test('a closure code is renamed with the version that the person saw, and an inactive one is activated', async () => {
  const change = `PUT ${CODES}/${REPAIRED.id}`;
  const activate = `POST ${CODES}/${NO_FAULT.id}/activate`;
  const server = catalogs({ [change]: () => REPAIRED, [activate]: () => NO_FAULT });
  const app = await openApp('/admin/closure-codes', server);
  await chooseAction(app.user, 'Repaired', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Repaired' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' on site');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([{ version: 1, name: 'Repaired on site' }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Edit Repaired' })).not.toBeInTheDocument());
  await chooseAction(app.user, 'No fault found', 'Activate');
  await waitFor(() => expect(server.sent(activate)).toEqual([{ version: 2 }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
});

test('the search finds a built-in type by its translated name', async () => {
  const server = catalogs();
  await openApp('/admin/work-types?search=inspec', server);
  expect((await rowOf('Inspection')).getByText('Built in')).toBeInTheDocument();
  expect(server.asked(`GET ${TYPES}`)).toEqual(['search=inspec&key=inspection&page=1&pageSize=25']);
});

test('a built-in type cannot be renamed, and one that is needed stays active', async () => {
  const route = `POST ${TYPES}/${INSPECTION.id}/deactivate`;
  const server = catalogs({ [route]: () => problem(409, 'work_type.needed') });
  const app = await openApp('/admin/work-types', server);
  const trigger = (await rowOf('Inspection')).getByRole('button', { name: 'Actions for Inspection' });
  await app.user.click(trigger);
  expect(listOf(trigger).queryByRole('menuitem', { name: 'Edit', hidden: true })).not.toBeInTheDocument();
  await app.user.click(await listOf(trigger).findByRole('menuitem', { name: 'Deactivate', hidden: true }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Deactivate Inspection' }));
  await app.user.click(question.getByRole('button', { name: 'Deactivate' }));
  await expectAlert('Requests need this work type, so it stays active.');
  expect(server.sent(route)).toEqual([{ version: 1 }]);
});

test('a type of the organization is added and renamed', async () => {
  const change = `PUT ${TYPES}/${CLEANING.id}`;
  const server = catalogs({ [`POST ${TYPES}`]: () => CLEANING, [change]: () => CLEANING });
  const app = await openApp('/admin/work-types', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a work type' }));
  const adding = within(await screen.findByRole('dialog', { name: 'Add a work type' }));
  await app.user.type(adding.getByRole('textbox', { name: /Name/ }), 'Moving');
  await app.user.click(adding.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`POST ${TYPES}`)).toEqual([{ name: 'Moving' }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Add a work type' })).not.toBeInTheDocument());
  await chooseAction(app.user, 'Cleaning', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Cleaning' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' 2');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([{ version: 3, name: 'Cleaning 2' }]));
});
