// @vitest-environment jsdom
import { Blob as NodeBlob, File as NodeFile } from 'node:buffer';
import { onlineManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import {
  APPROVED_PERMIT, DRAFT_PERMIT, HOT_WORK, onPermits, OWN_PERMIT, PERMITS, PUMP_PERMITS, PUMP_WORK, REVIEWED_PERMIT, SIGNED_FILE,
  SUSPENDED_PERMIT, TAKES_SIGNATURE,
} from '../../../test/permits';
import { listOf, rowOf } from '../../../test/queries';
import { CAN, PUMP_CHECK, sideRoutes } from '../../../test/workOrders';

vi.mock('../evidence/signaturePicture', async (original) => ({
  ...await original<object>(),
  pictureOfName: (name: string) => Promise.resolve(new File([name], 'signature-typed.png', { type: 'image/png' })),
}));

const NO_CONNECTION = /^No connection\. A permit is decided on the server/;
const pageOf = ({ item }: { item: { id: string } }) => `/work-permits/${item.id}`;
const post = ({ item }: { item: { id: string } }, step: string) => `POST ${PERMITS}/${item.id}/${step}`;
const WORK_PAGE = `/work-orders/${PUMP_CHECK.id}`;

const server = (more: Record<string, Handler | Reply> = {}) => onPermits(new FakeApi({
  'GET /me': account({ permissions: (['ViewWorkOrders', 'RequestWorkPermits', 'ApproveWorkPermits', 'StartWorkPermits'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  ...sideRoutes(PUMP_WORK),
  [`GET ${PUMP_WORK}`]: () => PUMP_CHECK,
  [`GET ${PUMP_WORK}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${PUMP_WORK}/files`]: () => ({ items: [], total: 0 }),
  [`GET ${PUMP_WORK}/history`]: () => ({ items: [], total: 0 }),
  [`GET /orgs/${NORTH.id}/locations`]: () => ({ items: [], total: 0 }),
}), { ...TAKES_SIGNATURE, ...more });
const dialogOf = async () => within(await screen.findByRole('dialog'));
type User = Awaited<ReturnType<typeof openApp>>['user'];

async function sign(user: User, button: string) {
  await user.click(await screen.findByRole('button', { name: button }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Type the name' }));
  await user.type(dialog.getByRole('textbox', { name: /^Full name/ }), 'Ada Yılmaz');
  return dialog;
}

beforeEach(() => {
  // Vitest cannot send a file of jsdom as a request body.
  vi.stubGlobal('File', NodeFile);
  vi.stubGlobal('Blob', NodeBlob);
});

afterEach(() => {
  vi.unstubAllGlobals();
  onlineManager.setOnline(true);
});

test('the list shows work, status and period on the clocks of the site, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/work-permits?site=${SITE.id}`, api);
  const table = within(await screen.findByRole('table', { name: 'Work permits' }));
  expect(table.getAllByRole('link', { name: 'Hot work' }).map((link) => link.getAttribute('href'))).toContain(pageOf(REVIEWED_PERMIT));
  expect(table.getByText('Waits for approval')).toBeInTheDocument();
  // Six o'clock UTC is nine o'clock in Istanbul.
  expect(table.getAllByText(/9:00.*5:00/)).toHaveLength(3);
  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(await listOf(status).findByRole('option', { name: 'Suspended', hidden: true }));
  await waitFor(() => expect(address()).toBe(`/work-permits?site=${SITE.id}&status=Suspended`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${PERMITS}`).at(-1)))).toMatchObject({ facilityId: SITE.id, state: 'Suspended' }));
});

test('a permit shows its terms, its crew and what is missing, and the approval is signed', async () => {
  const api = server();
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  expect(await screen.findByRole('heading', { level: 1, name: `Hot work: permit for ${PUMP_CHECK.number}` })).toBeInTheDocument();
  expect(screen.getByText('Somebody in the crew misses a document that the permit needs.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Crew' })).getByText('A document that this permit needs is missing or has expired.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'To check before the start' })).getAllByRole('listitem')).toHaveLength(2);
  expect(screen.getByText(/Cover the drain\./)).toBeInTheDocument();

  const dialog = await sign(user, 'Approve and sign');
  expect(dialog.getByText(new RegExp(`^I have checked the risks .*“Hot work” for ${PUMP_CHECK.number}`))).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Approve and sign' }));
  expect(await screen.findByText('Approved, not started')).toBeInTheDocument();
  expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toEqual([{ version: 5, fileId: SIGNED_FILE, note: null }]);
  expect(screen.queryByRole('button', { name: 'Approve and sign' })).not.toBeInTheDocument();
});

test('without a connection no step is offered, and nothing is kept to be sent later', async () => {
  const api = server();
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  const approve = await screen.findByRole('button', { name: 'Approve and sign' });
  act(() => onlineManager.setOnline(false));
  expect(await screen.findByText(NO_CONNECTION)).toBeInTheDocument();
  expect(approve).toHaveAttribute('aria-disabled', 'true');
  expect(screen.getByRole('button', { name: 'Refuse' })).toHaveAttribute('aria-disabled', 'true');
  await user.click(approve);
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

  act(() => onlineManager.setOnline(true));
  await waitFor(() => expect(approve).not.toHaveAttribute('aria-disabled', 'true'));
  expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toEqual([]);
});

test('a connection that breaks behind the open signature takes the approval away', async () => {
  const api = server();
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  const dialog = await sign(user, 'Approve and sign');
  expect(dialog.getByRole('button', { name: 'Approve and sign' })).toBeInTheDocument();
  act(() => onlineManager.setOnline(false));
  expect(await dialog.findByText(NO_CONNECTION)).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Approve and sign' })).not.toBeInTheDocument();
  expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toEqual([]);
  expect(api.sent(`POST ${PUMP_WORK}/files`)).toEqual([]);
});

test('whoever has a part in the work reads that somebody else goes on', async () => {
  await openApp(pageOf(OWN_PERMIT), server());
  expect(await screen.findByText(/^Somebody else has to take the next step\./)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Withdraw' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Confirm the review' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Approve and sign' })).not.toBeInTheDocument();
});

test('withdrawing a permit asks first', async () => {
  const api = server();
  const { user } = await openApp(pageOf(OWN_PERMIT), api);
  await user.click(await screen.findByRole('button', { name: 'Withdraw' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Withdraw' }));
  expect(question.getByText(/cannot be taken up again/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Cancel' }));
  expect(api.sent(post(OWN_PERMIT, 'withdraw'))).toEqual([]);

  await user.click(screen.getByRole('button', { name: 'Withdraw' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Withdraw' })).getByRole('button', { name: 'Withdraw' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(api.sent(post(OWN_PERMIT, 'withdraw'))).toEqual([{ version: 5 }]);
});

test('a refusal of the server stays readable, and the signature is not sent as a new file', async () => {
  const api = server({ [post(REVIEWED_PERMIT, 'approve')]: () => problem(409, 'work_permit.own_decision') });
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  const dialog = await sign(user, 'Approve and sign');
  await user.click(dialog.getByRole('button', { name: 'Approve and sign' }));
  await waitFor(() => expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toHaveLength(1));
  await expectAlert('Another person has to decide this, because you have a part in this work or its permit.');
  await user.click(dialog.getByRole('button', { name: 'Approve and sign' }));
  await waitFor(() => expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toHaveLength(2));
  expect(api.sent(`POST ${PUMP_WORK}/files`)).toHaveLength(1);
});

test('the refusal needs a reason, and it stands in the history', async () => {
  const api = server();
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  await user.click(await screen.findByRole('button', { name: 'Refuse' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Refuse' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' The drain is open. ');
  await user.click(dialog.getByRole('button', { name: 'Refuse' }));
  expect(await screen.findByText('The drain is open.')).toBeInTheDocument();
  expect(api.sent(post(REVIEWED_PERMIT, 'refuse'))).toEqual([{ version: 5, note: 'The drain is open.' }]);
});

test('the start sends the points that somebody confirmed at the place', async () => {
  const api = server();
  const { user } = await openApp(pageOf(APPROVED_PERMIT), api);
  await user.click(await screen.findByRole('button', { name: 'Start the permit' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Start the permit' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(api.sent(post(APPROVED_PERMIT, 'start'))).toEqual([]);
  await user.click(dialog.getByRole('checkbox', { name: 'A fire extinguisher stands ready.' }));
  await user.click(dialog.getByRole('checkbox', { name: 'The area is free of paper.' }));
  await user.click(dialog.getByRole('button', { name: 'Start the permit' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(api.sent(post(APPROVED_PERMIT, 'start'))).toEqual([{ version: 5, confirmed: [0, 1] }]);
});

test('a suspended permit shows who stopped it and why, and is renewed as a new draft', async () => {
  const api = server();
  const { user, address } = await openApp(pageOf(SUSPENDED_PERMIT), api);
  expect(await screen.findByText('Somebody smelled gas.')).toBeInTheDocument();
  expect(screen.getByText('Somebody has suspended this permit.')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Renew' }));
  const dialog = await dialogOf();
  for (const [label, day, clock] of [[/^Valid from/, '2027-01-05', '9:00 AM'], [/^Valid until/, '2027-01-05', '5:00 PM']] as const) {
    await user.type(dialog.getByRole('combobox', { name: label }), `${day}{Enter}`);
    const time = dialog.getByRole('textbox', { name: label });
    await user.clear(time);
    await user.type(time, clock);
    await user.tab();
  }

  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(pageOf(DRAFT_PERMIT)));
  expect(api.sent(post(SUSPENDED_PERMIT, 'renew'))).toEqual([{ validFrom: '2027-01-05T06:00:00.000Z', validUntil: '2027-01-05T14:00:00.000Z' }]);
});

test('a period that cannot be read is not saved', async () => {
  const api = server();
  const { user } = await openApp(pageOf(DRAFT_PERMIT), api);
  await user.click(await screen.findByRole('button', { name: 'Change' }));
  const dialog = await dialogOf();
  const time = await dialog.findByRole('textbox', { name: /^Valid until/ });
  await user.clear(time);
  await user.type(time, 'soon');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.getByRole('dialog')).toBeInTheDocument());
  expect(api.sent(`PUT ${PERMITS}/${DRAFT_PERMIT.item.id}`)).toEqual([]);
});

test('the page of the work says what is missing and asks for a permit with its crew', async () => {
  const api = server({ [`POST ${PERMITS}`]: () => DRAFT_PERMIT });
  const { user } = await openApp(WORK_PAGE, api);
  const needs = within(await screen.findByRole('list', { name: 'Permits that this work needs' }));
  expect(needs.getByText('Work may not begin')).toBeInTheDocument();
  expect(needs.getByText('There is no valid permit of this type.')).toBeInTheDocument();
  expect((await rowOf('Hot work')).getByText('Waits for approval')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Permits that are not needed any more' })).getByText('The tank stays closed.')).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Ask for a permit' }));
  const dialog = await dialogOf();
  await user.click(await dialog.findByRole('checkbox', { name: CAN.name }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  // The period is missing, so nothing is sent.
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(`POST ${PERMITS}`)).toEqual([]);
});

test('another type of permit says that the chosen people were taken out', async () => {
  const { user } = await openApp(WORK_PAGE, server());
  await user.click(await screen.findByRole('button', { name: 'Ask for a permit' }));
  const dialog = await dialogOf();
  await user.click(await dialog.findByRole('checkbox', { name: CAN.name }));
  const taken = 'The people were taken out because the type of permit changed. Choose them again.';
  expect(dialog.queryByText(taken)).not.toBeInTheDocument();
  await user.click(dialog.getByRole('combobox', { name: /^Type of permit/ }));
  await user.click(await screen.findByRole('option', { name: 'Confined space', hidden: true }));
  expect(await dialog.findByText(taken)).toBeInTheDocument();
  await user.click(await dialog.findByRole('checkbox', { name: CAN.name }));
  expect(dialog.queryByText(taken)).not.toBeInTheDocument();
});

test('an approval without a signature says what is missing', async () => {
  const api = server();
  const { user } = await openApp(pageOf(REVIEWED_PERMIT), api);
  await user.click(await screen.findByRole('button', { name: 'Approve and sign' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Approve and sign' }));
  expect(await dialog.findByText('Draw the signature or type the name first.')).toBeInTheDocument();
  expect(api.sent(post(REVIEWED_PERMIT, 'approve'))).toEqual([]);
});

test('taking a need away asks for a reason', async () => {
  const api = server({ [`PUT ${PUMP_WORK}/permit-requirements`]: () => ({ ...PUMP_PERMITS, needs: [] }) });
  const { user } = await openApp(WORK_PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Choose the permits needed' }));
  const dialog = await dialogOf();
  const hot = await dialog.findByRole('checkbox', { name: 'Hot work' });
  expect(hot).toBeChecked();
  expect(dialog.queryByRole('textbox', { name: /^Reason/ })).not.toBeInTheDocument();
  await user.click(hot);
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'No welding any more.');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${PUMP_WORK}/permit-requirements`)).toEqual([{ permitTypeIds: [], reason: 'No welding any more.' }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
});

test('whoever has a part in the work can add a need and take none away', async () => {
  const { user } = await openApp(WORK_PAGE, server({ [`GET ${PUMP_WORK}/permits`]: () => ({ ...PUMP_PERMITS, canLift: false }) }));
  await user.click(await screen.findByRole('button', { name: 'Choose the permits needed' }));
  const dialog = await dialogOf();
  expect(await dialog.findByRole('checkbox', { name: 'Hot work' })).toHaveAttribute('aria-disabled', 'true');
  expect(dialog.getByRole('checkbox', { name: 'Confined space' })).not.toHaveAttribute('aria-disabled', 'true');
  // A type without a published version cannot be needed.
  expect(dialog.queryByRole('checkbox', { name: 'Work on the roof' })).not.toBeInTheDocument();
});

test('a list that cannot be read says so', async () => {
  await openApp(`/work-permits?type=${HOT_WORK.id}`, server({ [`GET ${PERMITS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});
