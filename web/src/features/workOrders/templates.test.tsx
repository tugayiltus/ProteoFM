// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { FORM, LEAKS, procedureServer, PROCEDURES, PUMP_ROUND, VERSIONS } from '../../../test/procedures';
import { chooseAction, chooseEntry, listOf, rowOf } from '../../../test/queries';
import { DEPARTMENTS, ELECTRIC } from '../../../test/teams';
import { FILTER_CHANGE, TEMPLATES, WINDOWS } from '../../../test/templates';
import { READ, WAITING_TITLE } from '../../../test/translations';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';
import { PUMP_TEMPLATE } from '../../../test/workProcedure';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `${ORG}/work-order-templates`;

const templates = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${LIST}`]: () => ({ items: TEMPLATES, total: TEMPLATES.length }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  ...more,
});

test('the templates show their type and priority, and the filter goes to the server', async () => {
  const server = templates();
  await openApp('/admin/templates?state=active&search=fil', server);
  const row = await rowOf('Filter change');
  expect(row.getByText('Inspection')).toBeInTheDocument();
  expect(row.getByText('High')).toBeInTheDocument();
  expect(await (await rowOf('Windows')).findByText('Inactive')).toBeInTheDocument();
  expect(server.asked(`GET ${LIST}`)).toEqual(['search=fil&active=true&page=1&pageSize=25']);
});

test('the templates are read in the language of the reader, asked for once, and keep their original', async () => {
  const { name, title, description } = FILTER_CHANGE;
  const server = templates({
    [READ]: () => [{
      ...WAITING_TITLE, kind: 'Template', id: FILTER_CHANGE.id, partId: FILTER_CHANGE.id, original: { name, title, description },
      texts: { name: 'Filterwechsel', title: 'Filter wechseln', description: 'Den Filter aus dem Lager nehmen.' },
    }],
  });
  const { user } = await openApp('/admin/templates', server);
  const row = await rowOf('Filterwechsel');
  expect(row.getByText('Filterwechsel')).toHaveAttribute('lang', 'de');
  expect(row.getByText('Machine translation')).toBeInTheDocument();
  expect(row.queryByText('Filter wechseln')).toBeNull();
  expect(row.getByRole('button', { name: 'Actions for Filter change' })).toBeInTheDocument();
  expect((await rowOf('Windows')).queryByRole('button', { name: 'Show the original' })).toBeNull();
  expect(server.sent(READ)).toEqual([{ items: TEMPLATES.map(({ id }) => ({ kind: 'Template', id })), language: 'en' }]);

  await user.click(row.getByRole('button', { name: 'Show the original' }));
  expect(row.getByText('Filter change')).toHaveAttribute('lang', 'en');
});

test('a template without its translation, or after a change of its original, keeps its own name', async () => {
  const { title, description } = FILTER_CHANGE;
  const server = templates({
    [READ]: () => [
      { ...WAITING_TITLE, kind: 'Template', id: FILTER_CHANGE.id, original: { name: 'Old name', title, description }, texts: { name: 'Alter Name' } },
      { ...WAITING_TITLE, kind: 'Template', id: WINDOWS.id, state: 'Waiting', original: {
        name: WINDOWS.name, title: WINDOWS.title, description: WINDOWS.description,
      }, texts: null },
    ],
  });
  await openApp('/admin/templates', server);
  expect(await (await rowOf('Windows')).findByText(/^The translation is being made/)).toBeInTheDocument();
  await rowOf('Filter change');
  expect(screen.queryByText('Alter Name')).toBeNull();
});

test('a template is added, and a name in use is told', async () => {
  const server = templates({ [`POST ${LIST}`]: () => problem(409, 'work_order_template.name_taken') });
  const { user } = await openApp('/admin/templates', server);
  await user.click(await screen.findByRole('button', { name: 'Add a template' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a template' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' Filter ');
  await user.type(dialog.getByRole('textbox', { name: /^Subject/ }), 'Change the filter');
  await user.type(dialog.getByRole('textbox', { name: /^Description/ }), 'All of them.');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work type/ }), 'Inspection');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This name is already in use.');
  expect(server.sent(`POST ${LIST}`)).toEqual([{
    name: 'Filter', title: 'Change the filter', description: 'All of them.', workTypeId: INSPECTION.id, priority: 'None', estimateMinutes: null,
    departmentId: null, procedureId: null, followUps: [], materials: { vendorId: null, documentId: null, requiresParts: false },
  }]);
});

test('a template is changed with the version that the person saw, and an inactive one is activated', async () => {
  const change = `PUT ${LIST}/${FILTER_CHANGE.id}`;
  const activate = `POST ${LIST}/${WINDOWS.id}/activate`;
  const server = templates({ [change]: () => FILTER_CHANGE, [activate]: () => WINDOWS });
  const { user } = await openApp('/admin/templates', server);
  await chooseAction(user, 'Filter change', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Filter change' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([{
    version: 1, name: 'Filter change 2', title: FILTER_CHANGE.title, description: FILTER_CHANGE.description, workTypeId: INSPECTION.id,
    priority: 'High', estimateMinutes: 45, departmentId: null, procedureId: null, followUps: [],
    materials: { vendorId: null, documentId: null, requiresParts: false },
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Edit Filter change' })).not.toBeInTheDocument());
  await chooseAction(user, 'Windows', 'Activate');
  await waitFor(() => expect(server.sent(activate)).toEqual([{ version: 2 }]));
});

test('a change of the name keeps the department, the procedure and a follow-up whose question left the newest version', async () => {
  const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;
  const followUp = { fieldId: id('f3'), templateId: WINDOWS.id };
  const bound = {
    ...FILTER_CHANGE,
    department: { id: id('f1'), name: 'Electrical' },
    procedure: { id: id('f2'), code: 'P-1', title: 'Check the filter', publishedNumber: 2, isActive: true },
    followUps: [{ ...followUp, templateName: WINDOWS.name }],
  };
  const change = `PUT ${LIST}/${bound.id}`;
  const server = templates({ [`GET ${LIST}`]: () => ({ items: [bound], total: 1 }), [change]: () => bound,
    [`GET ${PROCEDURES}/${id('f2')}/versions/2`]: { ...VERSIONS[0], definition: FORM },
  });
  const { user } = await openApp('/admin/templates', server);
  await chooseAction(user, 'Filter change', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Filter change' }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Question/ })).toHaveTextContent('A question of an earlier version'));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([expect.objectContaining({
    name: 'Filter change 2', departmentId: id('f1'), procedureId: id('f2'), followUps: [followUp],
  })]));
});

test('a template gets a department, a procedure and follow-ups, and a circle is explained without losing them', async () => {
  const change = `PUT ${LIST}/${FILTER_CHANGE.id}`;
  const server = templates({
    ...procedureServer().routes,
    [`GET ${LIST}`]: () => ({ items: [FILTER_CHANGE, PUMP_TEMPLATE], total: 2 }),
    [`GET ${ORG}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
    [change]: () => problem(409, 'work_order_template.circle', { errors: { followUps: ['work_order_template.circle'] } }),
  });
  const { user } = await openApp('/admin/templates', server);
  await chooseAction(user, 'Filter change', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Filter change' }));
  expect(dialog.queryByRole('button', { name: 'Add follow-up' })).not.toBeInTheDocument();
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Department/ }), 'Operations › Electric');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  const add = dialog.getByRole('button', { name: 'Add follow-up' });
  await waitFor(() => expect(add).not.toHaveAttribute('aria-disabled'));
  await user.click(add);

  // An empty follow-up does not leave the browser.
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findAllByText('Fill in this field.')).not.toHaveLength(0);
  expect(server.sent(change)).toEqual([]);

  const question = dialog.getByRole('button', { name: /^Question/ });
  await user.click(question);
  await user.click(await listOf(question).findByRole('option', { name: 'Does the pump leak?', hidden: true }));
  await user.click(dialog.getByRole('combobox', { name: /^Template for the follow-up/ }));
  // The template that is being edited is not offered.
  await screen.findByRole('option', { name: 'Pump template', hidden: true });
  expect(screen.queryByRole('option', { name: 'Filter change', hidden: true })).not.toBeInTheDocument();
  await user.click(screen.getByRole('option', { name: 'Pump template', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  expect(await dialog.findAllByText(/^This template would lead back/)).not.toHaveLength(0);
  expect(question).toHaveTextContent('Does the pump leak?');
  expect(dialog.getByRole('button', { name: /Pump template/ })).toBeInTheDocument();
  expect(server.sent(change)).toEqual([expect.objectContaining({
    departmentId: ELECTRIC.id, procedureId: PUMP_ROUND.id, followUps: [{ fieldId: LEAKS, templateId: PUMP_TEMPLATE.id }],
  })]);
});

test('follow-ups go with their procedure and come back with it', async () => {
  const change = `PUT ${LIST}/${PUMP_TEMPLATE.id}`;
  const server = templates({
    ...procedureServer().routes, [`GET ${LIST}`]: () => ({ items: [PUMP_TEMPLATE], total: 1 }), [change]: () => PUMP_TEMPLATE,
  });
  const { user } = await openApp('/admin/templates', server);
  await chooseAction(user, 'Pump template', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit Pump template' }));
  dialog.getByRole('button', { name: /PMP-1 Pump round/ }).focus();
  await user.keyboard('{Backspace}');
  await waitFor(() => expect(dialog.queryByRole('group', { name: 'Follow-up 1' })).not.toBeInTheDocument());
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  expect(dialog.getByRole('group', { name: 'Follow-up 1' })).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Remove follow-up 1' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toEqual([expect.objectContaining({ procedureId: PUMP_ROUND.id, followUps: [] })]));
});

test('a template fills the form of new work, and only active ones are offered', async () => {
  const server = templates();
  const { user } = await openApp('/work-orders/new', server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Template/ }), 'Filter change');
  expect(screen.getByRole('textbox', { name: /^Subject/ })).toHaveValue('Change the filter');
  expect(screen.getByRole('textbox', { name: /^Description/ })).toHaveValue('Use the filter from the store.');
  expect(screen.getByRole('button', { name: /Inspection/ })).toBeInTheDocument();
  expect(screen.getByRole('spinbutton', { name: /^Estimate/ })).toHaveValue('45');
  expect(new URLSearchParams(server.asked(`GET ${LIST}`)[0]).get('active')).toBe('true');
});

test('what the person has typed stays until they confirm the template', async () => {
  const { user } = await openApp('/work-orders/new', templates());
  const subject = await screen.findByRole('textbox', { name: /^Subject/ });
  await user.type(subject, 'My own words');
  await user.click(screen.getByRole('combobox', { name: /^Template/ }));
  await user.click(await screen.findByRole('option', { name: 'Filter change', hidden: true }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Replace what is in the form?' }));
  expect(subject).toHaveValue('My own words');
  await user.click(question.getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  expect(subject).toHaveValue('My own words');
  await user.click(screen.getByRole('combobox', { name: /^Template/ }));
  await user.click(await screen.findByRole('option', { name: 'Filter change', hidden: true }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Replace' }));
  await waitFor(() => expect(subject).toHaveValue('Change the filter'));
});

test('a template whose type is inactive leaves the type to the person', async () => {
  const server = templates({ [`GET ${LIST}`]: () => ({ items: [{ ...WINDOWS, isActive: true }], total: 1 }) });
  const { user } = await openApp('/work-orders/new', server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Template/ }), 'Windows');
  expect(screen.getByRole('textbox', { name: /^Subject/ })).toHaveValue('Clean the windows');
  expect(screen.getByRole('combobox', { name: /^Work type/ })).toBeInTheDocument();
});
