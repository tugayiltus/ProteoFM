// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { inspectionServer, OPEN } from '../../../test/inspections';
import { LABEL_CODE, REVOKED_CODE } from '../../../test/labels';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import {
  FIRST_POINT, MISSED_PATROL, NIGHT_ROUTE, onSecurity, PATROLS, patrolServer, POINT_WORK, RAISED_AT, SECOND_POINT, THIRD_POINT, WAITING_PATROL,
} from '../../../test/security';
import { CAN } from '../../../test/workOrders';

const LIST = `GET ${PATROLS}`;
const PAGE = `/security/patrols/${WAITING_PATROL.id}`;
const ONE = `${PATROLS}/${WAITING_PATROL.id}`;
const VISIT = `POST ${ONE}/checkpoints/${FIRST_POINT.stop.id}/visit`;
const LEAVE_OUT = `POST ${ONE}/checkpoints/${FIRST_POINT.stop.id}/leave-out`;
const GUARD = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': GUARD,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const points = async () => within(await screen.findByRole('list', { name: 'Points' }));
const codeField = () => screen.findByRole('textbox', { name: /^Code of the label/ });

test('the list shows the shift, the state, the visited and the missed points, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/security/patrols?route=${NIGHT_ROUTE.id}&page=2`, api);
  const table = within(await screen.findByRole('table', { name: 'Patrols' }));
  expect(table.getAllByRole('link', { name: 'Night patrol' })[0]).toHaveAttribute('href', PAGE);
  expect(table.getAllByText('Main site · Night')).toHaveLength(2);
  expect(table.getByText('Not begun')).toBeInTheDocument();
  expect(table.getByText('3 points missed')).toBeInTheDocument();

  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(listOf(status).getByRole('option', { name: 'Missed', hidden: true }));
  await waitFor(() => expect(address()).toBe(`/security/patrols?route=${NIGHT_ROUTE.id}&status=Missed`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(api.asked(LIST).at(-1))))
    .toMatchObject({ programId: NIGHT_ROUTE.id, state: 'Missed', page: '1' }));
});

test('the filters of the address reach the server', async () => {
  const api = server();
  await openApp(`/security/patrols?show=mine&status=Late&site=${SITE.id}`, api);
  await screen.findByRole('table', { name: 'Patrols' });
  expect(Object.fromEntries(new URLSearchParams(api.asked(LIST)[0]))).toMatchObject({ mine: 'true', state: 'Late', facilityId: SITE.id });
});

test('the code of the label alone confirms a point, without asking where the phone is', async () => {
  const api = server();
  const { user, address } = await openApp(PAGE, api);
  expect((await screen.findAllByText('Check the back door.')).length).toBeGreaterThan(0);
  expect(screen.getByText(/The location of the phone is not asked for and not kept\./)).toBeInTheDocument();
  expect((await points()).getAllByText('Not visited yet')).toHaveLength(3);

  await user.type(await codeField(), `${LABEL_CODE}{Enter}`);
  await waitFor(() => expect(address()).toBe(`/inspections/${POINT_WORK}`));
  // The code is the whole message: no position goes with it.
  expect(api.sent(VISIT)).toEqual([{ code: LABEL_CODE }]);
});

test('the label of another place is refused, and the point stays the next one', async () => {
  const api = server();
  const { user, address } = await openApp(PAGE, api);
  const field = await codeField();
  await user.type(field, `${REVOKED_CODE}{Enter}`);
  await expectAlert('This is not the label of this point. Go to the place and scan its label.');
  expect(address()).toBe(PAGE);
  expect(field).toHaveValue(REVOKED_CODE);
  expect(screen.getByText('0 of 3 points visited')).toBeInTheDocument();
});

test('a point is left out only with a reason, counts as missed, and the next one comes', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Leave this place out' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(LEAVE_OUT)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' The door is locked. ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(LEAVE_OUT)).toEqual([{ reason: 'The door is locked.' }]);
  const list = await points();
  expect(await list.findByText('Left out')).toBeInTheDocument();
  expect(list.getByText('The door is locked.')).toBeInTheDocument();
  expect(screen.getByText('1 point missed')).toBeInTheDocument();
  expect(await codeField()).toBeInTheDocument();
});

test('a late visit does not take back that the point was missed', async () => {
  const { routes, handIn } = patrolServer();
  handIn(FIRST_POINT.stop.id, RAISED_AT);
  handIn(SECOND_POINT.stop.id);
  await openApp(PAGE, server(routes));
  const rows = (await points()).getAllByRole('listitem');
  const [first, second] = rows.map((row) => within(row));
  expect(first?.getByText('Visited')).toBeInTheDocument();
  expect(first?.getByText('Not visited in time')).toBeInTheDocument();
  expect(first?.getAllByText(/^Reported as missed: /)).toHaveLength(1);
  expect(second?.getByText('Visited')).toBeInTheDocument();
  expect(second?.queryByText('Not visited in time')).not.toBeInTheDocument();
  expect(screen.getByText('2 of 3 points visited')).toBeInTheDocument();
  expect(screen.getByText('1 point missed')).toBeInTheDocument();
});

test('a patrol that nobody began says so and offers nothing to do', async () => {
  await openApp(`/security/patrols/${MISSED_PATROL.id}`, server());
  expect(await screen.findByText(/^Nobody began this patrol in time/)).toBeInTheDocument();
  expect((await points()).getAllByText('Not visited in time')).toHaveLength(3);
  expect(screen.queryByRole('heading', { name: 'Next point' })).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Code of the label/ })).not.toBeInTheDocument();
});

test('with the last point the patrol is finished', async () => {
  const { routes, handIn } = patrolServer();
  [FIRST_POINT, SECOND_POINT, THIRD_POINT].forEach(({ stop }) => handIn(stop.id));
  await openApp(PAGE, server(routes));
  expect(await screen.findByText('3 of 3 points visited')).toBeInTheDocument();
  expect(screen.getByText('Finished')).toBeInTheDocument();
  expect((await points()).getAllByRole('link', { name: /^Answers: / })[0]).toHaveAttribute('href', `/inspections/${POINT_WORK}`);
  expect(screen.queryByRole('heading', { name: 'Next point' })).not.toBeInTheDocument();
});

test('whoever is not named at the point sees whom it waits for', async () => {
  const read = patrolServer().routes[`GET ${ONE}`] as () => { points: { stop: object }[] };
  await openApp(PAGE, server({ [`GET ${ONE}`]: () => {
    const patrol = read();
    return { ...patrol, points: patrol.points.map((one) => ({ ...one, stop: { ...one.stop, canOpen: false, canSettle: false } })) };
  } }));
  expect(await screen.findByText(`This point waits for ${CAN.name}.`)).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Code of the label/ })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Leave this place out' })).not.toBeInTheDocument();
});

test('the answers at a point lead back to the patrol', async () => {
  const { routes } = inspectionServer({ item: { ...OPEN, id: POINT_WORK, work: null, roundId: WAITING_PATROL.id, isPatrolRound: true } });
  await openApp(`/inspections/${POINT_WORK}`, server(routes));
  expect(await screen.findByRole('link', { name: 'Back to the round' })).toHaveAttribute('href', PAGE);
});
