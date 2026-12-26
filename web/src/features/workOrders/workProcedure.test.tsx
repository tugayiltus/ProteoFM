// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { OLD_ROUND, procedureServer, PROCEDURES, PUMP_ROUND } from '../../../test/procedures';
import { chooseEntry, listOf } from '../../../test/queries';
import { ELECTRIC } from '../../../test/teams';
import { FILTER_CHANGE } from '../../../test/templates';
import { WORK_TYPES } from '../../../test/workCatalog';
import { PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import { BOUND, DIFFERENCE, PUMP_TEMPLATE, READING } from '../../../test/workProcedure';
import type { WorkOrderDetails } from './workOrders';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const BIND = `PUT ${ONE}/procedure`;
const COMPARE = `GET ${ONE}/template-difference`;
const APPLY = `POST ${ONE}/template`;
const TEMPLATES = `${ORG}/work-order-templates`;
const CREATE = `POST ${ORG}/work-orders`;
const items = (all: object[]) => ({ items: all, total: all.length });

const READER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: null },
] });
const SAVED = { id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 };

const server = (work: WorkOrderDetails, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': PLANNER,
  [`GET ${ONE}`]: () => work,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/procedure`]: () => READING,
  ...sideRoutes(ONE),
  ...procedureServer().routes,
  [`GET ${TEMPLATES}`]: () => items([PUMP_TEMPLATE]),
  [`GET ${TEMPLATES}/${PUMP_TEMPLATE.id}`]: () => PUMP_TEMPLATE,
  [`GET ${ORG}/work-types`]: () => items(WORK_TYPES),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  ...more,
});

async function openDialog(user: UserEvent, name: string) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name }));
}

const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('whoever sees the work reads the bound version with all its questions, and nothing more', async () => {
  const api = server(BOUND, { 'GET /me': READER });
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByText('First pump round')).toBeInTheDocument();
  expect(api.asked(`GET ${ONE}/procedure`)).toEqual([]);
  await user.click(screen.getByRole('button', { name: 'Questions of this version' }));
  expect(await screen.findByText('1.1 Does the pump leak?')).toBeInTheDocument();
  expect(screen.getByText('Look below the seal.')).toBeInTheDocument();
  // A question that only some answers show is part of the form too.
  expect(screen.getByText('Where does it leak?')).toBeInTheDocument();
  expect(screen.getByText(/Shown only after some answers/)).toBeInTheDocument();
  expect(screen.getByText(/0 to 16 · bar/)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Try out as on the phone' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /procedure$|^Apply a template$/ })).not.toBeInTheDocument();
});

test('work without a procedure stays as it was for whoever only reads it', async () => {
  await openApp(PAGE, server(PUMP_CHECK, { 'GET /me': READER }));
  await screen.findByRole('heading', { name: 'History' });
  expect(screen.queryByRole('heading', { name: 'Procedure' })).not.toBeInTheDocument();
});

test('a planner binds an older version, and the choice stays after a conflict', async () => {
  let version = 4;
  const work = (): WorkOrderDetails => ({ ...PUMP_CHECK, canBindProcedure: true, version });
  const api = server(PUMP_CHECK, {
    [`GET ${ONE}`]: work,
    [BIND]: (body) => ((body as { version: number }).version === 5 ? SAVED : problem(409, 'version.conflict')),
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Choose procedure');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  expect(new URLSearchParams(api.asked(`GET ${PROCEDURES}`)[0]).get('published')).toBe('true');
  const number = dialog.getByRole('combobox', { name: /^Version/ });
  expect(number).toHaveTextContent('Version 2 (newest)');
  await user.click(number);
  await user.click(await listOf(number).findByRole('option', { name: 'Version 1', hidden: true }));

  version = 5;
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await user.click(await dialog.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(dialog.queryByRole('button', { name: 'Load the current version' })).not.toBeInTheDocument());
  expect(number).toHaveTextContent('Version 1');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  const procedure = { procedureId: PUMP_ROUND.id, number: 1 };
  expect(api.sent(BIND)).toEqual([{ version: 4, procedure }, { version: 5, procedure }]);
});

test('a planner removes the procedure after a question', async () => {
  const api = server(BOUND, { [BIND]: SAVED });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Remove procedure' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Remove procedure' }));
  expect(api.sent(BIND)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Remove procedure' }));
  await waitFor(() => expect(api.sent(BIND)).toEqual([{ version: BOUND.version, procedure: null }]));
});

test.each([
  ['InProgress', /^The work has started/],
  ['Closed', /^The work is over/],
] as const)('a planner learns why the procedure of work in the state %s is closed', async (status, reason) => {
  await openApp(PAGE, server({ ...BOUND, status, canBindProcedure: false }));
  expect(await screen.findByText(reason)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /procedure$|^Apply a template$/ })).not.toBeInTheDocument();
});

test('a template is compared first, and only the yes of the person applies it', async () => {
  const api = server({ ...PUMP_CHECK, canBindProcedure: true }, { [COMPARE]: DIFFERENCE, [APPLY]: SAVED });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Apply a template');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Template/ }), 'Pump template');
  const description = within(await dialog.findByRole('group', { name: 'Description' }));
  expect(description.getByText('Will be replaced')).toBeInTheDocument();
  expect(description.getByText('Measure the pressure.')).toBeInTheDocument();
  expect(description.getByText('Use the filter from the store.')).toBeInTheDocument();
  const procedure = within(dialog.getByRole('group', { name: 'Procedure' }));
  expect(procedure.getByText('Will be filled in')).toBeInTheDocument();
  expect(procedure.getByText('Pump round, version 2')).toBeInTheDocument();
  expect(dialog.queryByRole('group', { name: 'Estimated time' })).not.toBeInTheDocument();
  expect(api.asked(COMPARE)).toEqual([`templateId=${PUMP_TEMPLATE.id}`]);
  expect(api.sent(APPLY)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Replace and apply' }));
  await expectClosed();
  expect(api.sent(APPLY)).toEqual([{
    version: 4, templateId: PUMP_TEMPLATE.id, templateVersion: 1, procedureNumber: 2, isConfirmed: true,
  }]);
});

test('after a conflict the comparison is read again, shows what is new and asks once more', async () => {
  const newer = {
    ...DIFFERENCE, version: 5,
    proposed: { ...DIFFERENCE.proposed, procedure: { procedureId: PUMP_ROUND.id, number: 3, title: PUMP_ROUND.title } },
  };
  let current = DIFFERENCE;
  const api = server({ ...PUMP_CHECK, canBindProcedure: true }, {
    [COMPARE]: () => current,
    [APPLY]: () => {
      if (current === newer) {
        return SAVED;
      }

      current = newer;
      return problem(409, 'version.conflict');
    },
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Apply a template');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Template/ }), 'Pump template');
  await user.click(await dialog.findByRole('button', { name: 'Replace and apply' }));

  await expectAlert('Something changed in the meantime, so nothing was applied.');
  const procedure = within(dialog.getByRole('group', { name: 'Procedure' }));
  expect(procedure.getByText('Pump round, version 3')).toBeInTheDocument();
  expect(procedure.getByText('New since your last look')).toBeInTheDocument();
  expect(within(dialog.getByRole('group', { name: 'Description' })).queryByText('New since your last look')).not.toBeInTheDocument();
  expect(dialog.getByRole('button', { name: /Pump template/ })).toBeInTheDocument();
  expect(api.sent(APPLY)).toHaveLength(1);

  await user.click(dialog.getByRole('button', { name: 'Replace and apply' }));
  await expectClosed();
  expect(api.sent(APPLY)[1]).toEqual({
    version: 5, templateId: PUMP_TEMPLATE.id, templateVersion: 1, procedureNumber: 3, isConfirmed: true,
  });
});

test('a template that replaces nothing is applied without a confirmed loss', async () => {
  const difference = { ...DIFFERENCE, overwrites: [], current: { ...DIFFERENCE.current, description: '' } };
  const api = server({ ...PUMP_CHECK, canBindProcedure: true }, { [COMPARE]: difference, [APPLY]: SAVED });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Apply a template');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Template/ }), 'Pump template');
  await user.click(await dialog.findByRole('button', { name: 'Apply' }));
  await waitFor(() => expect(api.sent(APPLY)).toEqual([expect.objectContaining({ isConfirmed: false })]));
});

test('a planner enters follow-up work from the template that the work suggests', async () => {
  const work = { ...BOUND, asset: null, template: { id: PUMP_TEMPLATE.id, name: PUMP_TEMPLATE.name } };
  const api = server(work, { [`GET ${TEMPLATES}/${FILTER_CHANGE.id}`]: FILTER_CHANGE, [CREATE]: () => Response.json(SAVED, { status: 201 }) });
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByText('After the question: Does the pump leak?')).toBeInTheDocument();
  await user.click(screen.getByRole('link', { name: 'Enter work: Filter change' }));
  expect(await screen.findByRole('textbox', { name: /^Subject/ })).toHaveValue(FILTER_CHANGE.title);
  await user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(api.sent(CREATE)).toEqual([expect.objectContaining({
    templateId: FILTER_CHANGE.id, facilityId: SITE.id, locationId: BUILDING.id, title: FILTER_CHANGE.title, workTypeId: FILTER_CHANGE.workType.id,
  })]));
});

test('new work from a template names its procedure and gets its department', async () => {
  const api = server(PUMP_CHECK, { [CREATE]: () => Response.json(SAVED, { status: 201 }) });
  const { user } = await openApp(`/work-orders/new?template=${PUMP_TEMPLATE.id}&place=${SITE.id}`, api);
  expect(await screen.findByText('The template brings the procedure Pump round, version 2.')).toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: /^Procedure/ })).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(api.sent(CREATE)).toEqual([expect.objectContaining({
    templateId: PUMP_TEMPLATE.id, departmentId: ELECTRIC.id, facilityId: SITE.id, locationId: null,
  })]));
  expect(api.sent(CREATE)[0]).not.toHaveProperty('procedure');
});

test('new work gets a chosen procedure, and a template with an archived one says what to do', async () => {
  const archived = {
    ...PUMP_TEMPLATE, procedure: { id: OLD_ROUND.id, code: OLD_ROUND.code, title: OLD_ROUND.title, publishedNumber: 1, isActive: false },
  };
  const api = server(PUMP_CHECK, {
    [`GET ${TEMPLATES}/${PUMP_TEMPLATE.id}`]: archived, [CREATE]: () => problem(409, 'procedure.archived'),
  });
  const { user } = await openApp(`/work-orders/new?template=${PUMP_TEMPLATE.id}&place=${SITE.id}`, api);
  expect(await screen.findByText(/^The procedure Old round of this template is archived/)).toBeInTheDocument();
  screen.getByRole('button', { name: /Pump template/ }).focus();
  await user.keyboard('{Backspace}');
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  // The values of the template stay without it.
  expect(screen.getByRole('textbox', { name: /^Subject/ })).toHaveValue(PUMP_TEMPLATE.title);
  await user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(api.sent(CREATE)).toEqual([expect.objectContaining({ procedure: { procedureId: PUMP_ROUND.id, number: 2 } })]));
  expect(api.sent(CREATE)[0]).not.toHaveProperty('templateId');
  expect(screen.getByRole('button', { name: /PMP-1 Pump round/ })).toBeInTheDocument();
});
