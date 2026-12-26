// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { inspectionServer, OPEN } from '../../../test/inspections';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import {
  FINISHED_ROUND, FIRST_STOP, inspectionRounds, MISSED_ROUND, MORNING, ROUNDS, roundServer, SECOND_STOP, WAITING_ROUND,
} from '../../../test/rounds';

const LIST = `GET ${ROUNDS}`;
const PAGE = `/inspection-rounds/${WAITING_ROUND.id}`;
const ONE = `${ROUNDS}/${WAITING_ROUND.id}`;
const BEGIN = `POST ${ONE}/checkpoints/${FIRST_STOP.id}/open`;
const SETTLE = `POST ${ONE}/checkpoints/${FIRST_STOP.id}/settle`;
const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': TECHNICIAN,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  ...inspectionRounds(),
  ...more,
});
const stops = async () => within(await screen.findByRole('list', { name: 'Checkpoints' }));

test('the list shows the state, the progress and the result, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/inspection-rounds?program=${MORNING.id}&page=2`, api);
  const table = within(await screen.findByRole('table', { name: 'Inspection rounds' }));
  expect(table.getByText('Not begun')).toBeInTheDocument();
  expect(table.getByText('Missed')).toBeInTheDocument();
  expect(table.getByText('66.67%')).toBeInTheDocument();
  expect(table.getAllByText('0 of 2 settled')).toHaveLength(2);
  expect(table.getAllByRole('link', { name: 'Morning round' })[0]).toHaveAttribute('href', PAGE);
  expect(screen.getByText('Program: Morning round')).toBeInTheDocument();

  const status = screen.getByRole('combobox', { name: /^Status/ });
  await user.click(status);
  await user.click(listOf(status).getByRole('option', { name: 'Missed', hidden: true }));
  await waitFor(() => expect(address()).toBe(`/inspection-rounds?program=${MORNING.id}&status=Missed`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(api.asked(LIST).at(-1))))
    .toMatchObject({ programId: MORNING.id, state: 'Missed', page: '1' }));
});

test('the filters of the address reach the server', async () => {
  const api = server();
  await openApp(`/inspection-rounds?show=mine&status=Late&site=${SITE.id}`, api);
  await screen.findByRole('table', { name: 'Inspection rounds' });
  expect(Object.fromEntries(new URLSearchParams(api.asked(LIST)[0]))).toMatchObject({ mine: 'true', state: 'Late', facilityId: SITE.id });
});

test('only the next checkpoint can begin, and it leads to its inspection', async () => {
  const { routes } = roundServer({ inspection: OPEN.id });
  const api = server({ ...routes, ...inspectionServer({ item: { ...OPEN, work: null, roundId: WAITING_ROUND.id } }).routes });
  const { user, address } = await openApp(PAGE, api);
  expect(await screen.findByText('The key hangs at the reception.')).toBeInTheDocument();
  expect((await stops()).getAllByText('Not visited yet')).toHaveLength(2);
  await user.click(screen.getByRole('button', { name: 'Begin the inspection here' }));
  await waitFor(() => expect(address()).toBe(`/inspections/${OPEN.id}`));
  expect(api.sent(BEGIN)).toHaveLength(1);
  // From the inspection the way leads back into the round.
  await user.click(await screen.findByRole('link', { name: 'Back to the round' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(await screen.findByRole('link', { name: 'Open the inspection' })).toHaveAttribute('href', `/inspections/${OPEN.id}`);
  expect(screen.queryByRole('button', { name: 'Begin the inspection here' })).not.toBeInTheDocument();
});

test('a checkpoint without an inspection needs a kind and a reason, and then the next one comes', async () => {
  const { routes } = roundServer();
  const api = server(routes);
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Go on without an inspection' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(SETTLE)).toEqual([]);

  await user.click(dialog.getByRole('radio', { name: /^Not applicable/ }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' The pump is away. ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(SETTLE)).toEqual([{ outcome: 'NotApplicable', reason: 'The pump is away.' }]);
  const list = await stops();
  expect(await list.findByText('Not applicable')).toBeInTheDocument();
  expect(list.getByText('The pump is away.')).toBeInTheDocument();
  expect(screen.getByText('1 of 2 settled')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Begin the inspection here' })).toBeInTheDocument();
});

test('a refused step keeps the reason and shows what the server said', async () => {
  const api = server({ [SETTLE]: () => problem(409, 'inspection_round.not_next') });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Go on without an inspection' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('radio', { name: /^Left out/ }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'No time');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Settle the checkpoints in their order. Load the round again.');
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('No time');
});

test('whoever is not named at the checkpoint sees whom the round waits for', async () => {
  const { routes } = roundServer();
  const details = routes[`GET ${ONE}`] as () => { checkpoints: object[] };
  const api = server({ [`GET ${ONE}`]: () => {
    const round = details();
    return { ...round, checkpoints: round.checkpoints.map((one) => ({ ...one, canOpen: false, canSettle: false })) };
  } });
  await openApp(PAGE, api);
  expect(await screen.findByText('This checkpoint waits for Can Demir.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Go on without an inspection' })).not.toBeInTheDocument();
});

test('a finished round shows its score, and one without a counted checkpoint says that it has none', async () => {
  const { routes, handIn } = roundServer();
  handIn(FIRST_STOP.id, 50, true);
  handIn(SECOND_STOP.id, null);
  await openApp(PAGE, server(routes));
  const list = await stops();
  expect(list.getByText('50%')).toBeInTheDocument();
  expect(screen.getByText('No checkpoint was scored, so this round has no score.')).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Next checkpoint' })).not.toBeInTheDocument();
});

test('the score of a finished round stands with its state', async () => {
  await openApp(`/inspection-rounds/${FINISHED_ROUND.id}`, server());
  expect(await screen.findByText('66.67%')).toBeInTheDocument();
  // The state, and the name of the time at which it was finished.
  expect(screen.getAllByText('Finished')).toHaveLength(2);
});

test('a missed round cannot begin any more and says what to do', async () => {
  await openApp(`/inspection-rounds/${MISSED_ROUND.id}`, server());
  expect(await screen.findByText(/^Nobody began this round in time, so it cannot be done any more/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Begin the inspection here' })).not.toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Morning round' })).toHaveAttribute('href', `/inspection-programs/${MORNING.id}`);
});
