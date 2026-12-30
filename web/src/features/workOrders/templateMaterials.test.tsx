// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { MANUAL, PHOTO } from '../../../test/files';
import { SITE, TREE } from '../../../test/locations';
import { SEAL_CHANGE } from '../../../test/materials';
import { openApp } from '../../../test/openApp';
import { GREASE, LARGE_SEAL, PARTS, SMALL_SEAL, STOCK_RIGHTS } from '../../../test/parts';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { chooseAction, chooseEntry, listOf } from '../../../test/queries';
import { PUMP_CARE } from '../../../test/vendors';
import { WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `${ORG}/work-order-templates`;
const CHANGE = `PUT ${LIST}/${SEAL_CHANGE.id}`;
const EVERYTHING = [...WHOLE_ORGANIZATION, ...STOCK_RIGHTS];

const server = (more: Record<string, Handler | Reply> = {}, permissions = EVERYTHING) => new FakeApi({
  'GET /me': account({ permissions }),
  [`GET ${LIST}`]: () => ({ items: [SEAL_CHANGE], total: 1 }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${PARTS}`]: () => ({ items: [SMALL_SEAL, LARGE_SEAL, GREASE], total: 3 }),
  [`GET ${ORG}/vendors`]: () => ({ items: [PUMP_CARE], total: 1 }),
  ...procedureServer({ files: [MANUAL, PHOTO] }).routes,
  [CHANGE]: () => SEAL_CHANGE,
  ...more,
});

async function editTemplate(api: FakeApi) {
  const { user } = await openApp('/admin/templates', api);
  await chooseAction(user, SEAL_CHANGE.name, 'Edit');
  return { user, dialog: within(await screen.findByRole('dialog', { name: `Edit ${SEAL_CHANGE.name}` })) };
}

const materialsSent = (api: FakeApi) => api.sent(CHANGE).map((body) => (body as { materials: object }).materials);

test('a template keeps its materials when only its name changes', async () => {
  const api = server();
  const { user, dialog } = await editTemplate(api);
  const first = within(dialog.getByRole('group', { name: 'Part 1' }));
  expect(first.getByRole('button', { name: /SEAL-25 · Shaft seal/ })).toBeInTheDocument();
  expect(first.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('2');
  expect(first.getByRole('checkbox', { name: 'Each piece needs its serial number' })).toBeChecked();
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(materialsSent(api)).toEqual([{
    parts: [{ partId: SMALL_SEAL.id, quantity: 2, spareQuantity: 1, needsSerial: true }],
    expectedCost: 450, currency: 'TRY', vendorId: PUMP_CARE.id, documentId: MANUAL.id, requiresParts: true,
  }]));
});

test('what a person may not see is named as hidden and is not sent back as empty', async () => {
  const api = server({
    [`GET ${LIST}`]: () => ({
      items: [{ ...SEAL_CHANGE, materials: { ...SEAL_CHANGE.materials, parts: [], expectedCost: null, currency: null, vendor: null } }], total: 1,
    }),
  }, WHOLE_ORGANIZATION.filter(({ permission }) => !permission.endsWith('Vendors')));
  const { user, dialog } = await editTemplate(api);
  expect(dialog.getByText(/^You may not see parts/)).toBeInTheDocument();
  expect(dialog.getByText(/^You may not see costs/)).toBeInTheDocument();
  expect(dialog.getByText(/^You may not see vendors/)).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Add a part' })).not.toBeInTheDocument();
  expect(dialog.queryByRole('spinbutton', { name: /^Expected cost/ })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('checkbox', { name: 'The work starts only when its parts are there' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(materialsSent(api)).toEqual([{ documentId: MANUAL.id, requiresParts: false }]));
});

test('a person who sees the vendors of some sites learns that another one can be hidden', async () => {
  const api = server({
    [`GET ${LIST}`]: () => ({ items: [{ ...SEAL_CHANGE, materials: { ...SEAL_CHANGE.materials, vendor: null } }], total: 1 }),
  }, EVERYTHING.map((right) => (right.permission === 'ViewVendors' ? { ...right, facilityIds: [SITE.id] } : right)));
  const { dialog } = await editTemplate(api);
  expect(dialog.getByText(/^You see the vendors of your own sites only/)).toBeInTheDocument();
});

test('a part is added and removed, an empty or repeated one does not leave the browser', async () => {
  const api = server();
  const { user, dialog } = await editTemplate(api);
  await user.click(dialog.getByRole('button', { name: 'Add a part' }));
  const second = within(dialog.getByRole('group', { name: 'Part 2' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(second.getByRole('spinbutton', { name: /^Quantity/ })).toBeInvalid());
  expect(within(dialog.getByRole('group', { name: 'Part 1' })).getByRole('spinbutton', { name: /^Quantity/ })).toBeValid();

  await chooseEntry(user, second.getByRole('combobox', { name: /^Part/ }), 'SEAL-25 · Shaft seal');
  await user.type(second.getByRole('spinbutton', { name: /^Quantity/ }), '1');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findAllByText('This part is already in the list.')).not.toHaveLength(0);
  expect(api.sent(CHANGE)).toEqual([]);

  await user.click(dialog.getByRole('button', { name: 'Remove part 1' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(materialsSent(api)).toEqual([expect.objectContaining({
    parts: [{ partId: SMALL_SEAL.id, quantity: 1, spareQuantity: 0, needsSerial: false }],
  })]));
});

test('the server says which quantity it does not take, and the entries stay', async () => {
  const api = server({ [CHANGE]: () => problem(400, 'validation.failed', { errors: { quantity: ['not_supported'] } }) });
  const { user, dialog } = await editTemplate(api);
  const quantity = dialog.getByRole('spinbutton', { name: /^Quantity/ });
  await user.clear(quantity);
  await user.type(quantity, '1.5');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(quantity).toBeInvalid());
  expect(dialog.getAllByText('Check this quantity. Some units are counted whole only.')).not.toHaveLength(0);
  expect(quantity).toHaveValue('1.5');
});

test('only documents of the procedure are offered, and the choice goes with the procedure', async () => {
  const api = server();
  const { user, dialog } = await editTemplate(api);
  const field = dialog.getByRole('combobox', { name: /^Document for the work/ });
  await waitFor(() => expect(field).toHaveTextContent('manual.pdf'));
  await user.click(field);
  expect(await listOf(field).findByRole('option', { name: 'manual.pdf', hidden: true })).toBeInTheDocument();
  expect(listOf(field).queryByRole('option', { name: 'pump.jpg', hidden: true })).not.toBeInTheDocument();
  await user.keyboard('{Escape}');

  dialog.getByRole('button', { name: new RegExp(`${PUMP_ROUND.code} ${PUMP_ROUND.title}`) }).focus();
  await user.keyboard('{Backspace}');
  expect(await dialog.findByText('The work can get a document once a procedure is chosen.')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(materialsSent(api)).toEqual([expect.objectContaining({ documentId: null })]));
});
