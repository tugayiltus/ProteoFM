// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CATEGORIES, DRIVE, FAN, OLD, POWER, PUMP } from '../../../test/categories';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';
import { keyFor } from './attributes';

const ROOT = `/orgs/${NORTH.id}/asset-categories`;
const LIST = `GET ${ROOT}`;
const FIELDS = `PUT ${ROOT}/${PUMP.id}/attributes`;

const person = (permissions: Permission[] = ['ViewAssets', 'ManageCategories']) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });

const categories = (more: Record<string, Handler | Reply> = {}, who = person()) => new FakeApi({
  'GET /me': who, [LIST]: () => ({ items: CATEGORIES, total: CATEGORIES.length }), ...more,
});

const sent = ({ id: _id, isActive: _isActive, ...attribute }: typeof POWER) => attribute;

async function openFields(more: Record<string, Handler | Reply> = {}) {
  const server = categories({ [FIELDS]: () => PUMP, ...more });
  const app = await openApp('/admin/categories', server);
  await chooseAction(app.user, 'Pumps', 'Fields');
  const dialog = within(await screen.findByRole('dialog', { name: 'Fields of Pumps' }));
  const choose = async (field: string, action: string) => {
    const trigger = dialog.getByRole('button', { name: `Actions for ${field}` });
    await app.user.click(trigger);
    await app.user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
  };
  const save = () => app.user.click(dialog.getByRole('button', { name: 'Save' }));
  return { server, app, dialog, choose, save };
}

test('the list shows the active fields and the filter goes to the server', async () => {
  const server = categories();
  await openApp('/admin/categories?state=active&search=pu', server);
  expect((await rowOf('Pumps')).getByText('Power, Drive')).toBeInTheDocument();
  expect((await rowOf('Fans')).getByText('No fields')).toBeInTheDocument();
  expect((await rowOf('Old machines')).getByText('Inactive')).toBeInTheDocument();
  expect(server.asked(LIST)).toEqual(['search=pu&active=true&page=1&pageSize=25']);
});

test('a category is added, and a code in use is told', async () => {
  const server = categories({ [`POST ${ROOT}`]: () => problem(409, 'category.code_taken') });
  const app = await openApp('/admin/categories', server);
  await app.user.click(await screen.findByRole('button', { name: 'Add a category' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a category' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), 'Boilers');
  await app.user.type(dialog.getByRole('textbox', { name: /Code/ }), ' FAN ');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This code is already in use.');
  expect(server.sent(`POST ${ROOT}`)).toEqual([{ name: 'Boilers', code: 'FAN' }]);
});

test('a category is renamed with the version that the person saw', async () => {
  const route = `PUT ${ROOT}/${FAN.id}`;
  const server = categories({ [route]: () => FAN });
  const app = await openApp('/admin/categories', server);
  await chooseAction(app.user, 'Fans', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Fans' }));
  await app.user.type(dialog.getByRole('textbox', { name: /Name/ }), ' 2');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 1, name: 'Fans 2', code: 'FAN' }]));
});

test('a new choice gets a key of its own and its options line by line', async () => {
  const { server, app, dialog, save } = await openFields();
  await app.user.click(dialog.getByRole('button', { name: 'Add a field' }));
  const added = within(dialog.getByRole('group', { name: 'Field 3' }));
  const label = added.getByRole('textbox', { name: /Label/ });
  await waitFor(() => expect(label).toHaveFocus());
  // An inactive field has this key already. The new one must not take over its values.
  await app.user.type(label, 'Color');
  const type = added.getByRole('combobox', { name: 'Kind of value' });
  await app.user.click(type);
  await app.user.click(await listOf(type).findByRole('option', { name: 'Choice', hidden: true }));
  await app.user.type(added.getByRole('textbox', { name: /Options/ }), 'Red\n\n Blue ');
  await save();
  await waitFor(() => expect(server.sent(FIELDS)).toEqual([{
    version: 4,
    attributes: [sent(POWER), sent(DRIVE), {
      key: 'color_2', group: 'Physical', label: 'Color', type: 'Choice', unit: null, options: ['Red', 'Blue'], isRequired: false,
    }],
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('fields are moved, removed and taken back', async () => {
  const { server, app, dialog, choose, save } = await openFields();
  await choose('Drive', 'Move up');
  await choose('Power', 'Remove');
  expect(dialog.getByRole('button', { name: 'Add a field' })).toHaveFocus();
  await app.user.click(dialog.getByRole('button', { name: 'Restore Color' }));
  await save();
  await waitFor(() => expect(server.sent(FIELDS)).toEqual([{
    version: 4,
    attributes: [sent(DRIVE), { key: 'color', group: 'Physical', label: 'Color', type: 'Text', unit: null, options: [], isRequired: false }],
  }]));
});

test('a field without a label or options is not sent', async () => {
  const { server, app, dialog, save } = await openFields();
  const power = within(dialog.getByRole('group', { name: 'Power' })).getByRole('textbox', { name: /Label/ });
  await app.user.clear(power);
  await app.user.clear(dialog.getByRole('textbox', { name: /Options/ }));
  await save();
  await waitFor(() => expect(power).toHaveFocus());
  expect(power).toHaveAccessibleDescription(/Fill in this field/);
  expect(dialog.getByRole('textbox', { name: /Options/ })).toHaveAccessibleDescription(/Fill in this field/);
  expect(server.sent(FIELDS)).toEqual([]);
});

test('a refusal of the server stands beside its field', async () => {
  const { dialog, app, save } = await openFields({
    [FIELDS]: () => problem(400, 'validation', { errors: { 'attributes[1].options': ['not_supported'] } }),
  });
  await app.user.type(dialog.getByRole('textbox', { name: /Options/ }), '\nBelt');
  await save();
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /Options/ })).toHaveAccessibleDescription(/Check this value/));
});

test('a used field keeps its type', async () => {
  const { app, dialog, save } = await openFields({ [FIELDS]: () => problem(409, 'category.attribute_in_use') });
  await app.user.type(dialog.getByRole('textbox', { name: /Unit/ }), 'h');
  await save();
  await expectAlert('Assets have a value for this field');
  expect(dialog.getByRole('textbox', { name: /Unit/ })).toHaveValue('kWh');
});

test('deactivating asks first, activating does not', async () => {
  const off = `POST ${ROOT}/${FAN.id}/deactivate`;
  const on = `POST ${ROOT}/${OLD.id}/activate`;
  const server = categories({ [off]: () => FAN, [on]: () => OLD });
  const app = await openApp('/admin/categories', server);
  await chooseAction(app.user, 'Fans', 'Deactivate');
  const question = within(await screen.findByRole('alertdialog', { name: 'Deactivate Fans' }));
  expect(server.sent(off)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Deactivate' }));
  await waitFor(() => expect(server.sent(off)).toEqual([{ version: 1 }]));
  await chooseAction(app.user, 'Old machines', 'Activate');
  await waitFor(() => expect(server.sent(on)).toEqual([{ version: 2 }]));
});

test('a person without the right only reads', async () => {
  await openApp('/admin/categories', categories({}, person(['ViewAssets'])));
  await rowOf('Pumps');
  expect(screen.queryByRole('button', { name: 'Add a category' })).toBeNull();
  expect(screen.queryByRole('button', { name: /Actions for/ })).toBeNull();
  expect(screen.queryByRole('link', { name: 'Asset categories', hidden: true })).toBeNull();
});

test.each([
  ['Rated power', [], 'rated_power'],
  ['Işık şiddeti', [], 'isik_siddeti'],
  ['2. Größe', [], 'field_2_grosse'],
  ['電力', [], 'field'],
  ['Power', ['power', 'power_2'], 'power_3'],
  ['x'.repeat(60), ['x'.repeat(50)], `${'x'.repeat(48)}_2`],
])('the key for %s', (label, taken, key) => {
  expect(keyFor(label, new Set(taken))).toBe(key);
});
