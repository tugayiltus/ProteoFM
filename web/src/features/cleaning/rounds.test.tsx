// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import {
  CLEANING_ROUNDS, cleaningServer, FIRST_PLACE, MAKE_UP, MISSED_CLEANING, MORNING_CLEANING, onCleaning, PLACE_WORK, SECOND_PLACE, THIRD_PLACE,
  WAITING_CLEANING,
} from '../../../test/cleaning';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { inspectionServer, OPEN } from '../../../test/inspections';
import { LABEL_CODE, REVOKED_CODE } from '../../../test/labels';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { PUMP_CHECK } from '../../../test/workOrders';

const LIST = `GET ${CLEANING_ROUNDS}`;
const PAGE = `/cleaning/rounds/${WAITING_CLEANING.id}`;
const ONE = `${CLEANING_ROUNDS}/${WAITING_CLEANING.id}`;
const CONFIRM = `POST ${ONE}/checkpoints/${FIRST_PLACE.stop.id}/confirm`;
const LEAVE_OUT = `POST ${ONE}/checkpoints/${FIRST_PLACE.stop.id}/leave-out`;
const CHECK = `POST ${ONE}/check`;
const CLEANER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => onCleaning(new FakeApi({
  'GET /me': CLEANER,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const places = async () => within(await screen.findByRole('list', { name: 'Places' }));
const codeField = () => screen.findByRole('textbox', { name: /^Code of the label/ });

/** A round in which every place was cleaned. */
const cleanedRound = (canCheck = true) => {
  const { routes, handIn } = cleaningServer({ canCheck });
  [FIRST_PLACE, SECOND_PLACE, THIRD_PLACE].forEach(({ stop }) => handIn(stop.id));
  return routes;
};

test('the list shows the zone, the shift, the state and the progress, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/cleaning/rounds?program=${MORNING_CLEANING.id}&page=2`, api);
  const table = within(await screen.findByRole('table', { name: 'Cleaning rounds' }));
  expect(table.getAllByRole('link', { name: 'Laboratory cleaning' })[0]).toHaveAttribute('href', PAGE);
  expect(table.getAllByText('Main site · Laboratory · Morning')).toHaveLength(3);
  expect(table.getAllByText('Not begun')).toHaveLength(2);
  expect(table.getByText('Make-up round')).toBeInTheDocument();
  expect(table.getByText('Missed')).toBeInTheDocument();
  expect(table.getAllByText('0 of 3 places cleaned')).toHaveLength(2);
  expect(screen.getByText('Program: Laboratory cleaning')).toBeInTheDocument();

  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(listOf(status).getByRole('option', { name: 'Missed', hidden: true }));
  await waitFor(() => expect(address()).toBe(`/cleaning/rounds?program=${MORNING_CLEANING.id}&status=Missed`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(api.asked(LIST).at(-1))))
    .toMatchObject({ programId: MORNING_CLEANING.id, state: 'Missed', page: '1' }));
});

test('the filters of the address reach the server', async () => {
  const api = server();
  await openApp(`/cleaning/rounds?show=mine&status=Late&site=${SITE.id}`, api);
  await screen.findByRole('table', { name: 'Cleaning rounds' });
  expect(Object.fromEntries(new URLSearchParams(api.asked(LIST)[0]))).toMatchObject({ mine: 'true', state: 'Late', facilityId: SITE.id });
});

test('without a camera the typed code of the label begins the next place', async () => {
  const api = server(cleaningServer().routes);
  const { user, address } = await openApp(PAGE, api);
  expect(await screen.findByText('The key hangs at the reception.')).toBeInTheDocument();
  expect((await places()).getAllByText('Not cleaned yet')).toHaveLength(3);
  expect(screen.getByText('Floor cleaner, Glass cleaner')).toBeInTheDocument();
  expect(screen.getByText('Mop')).toBeInTheDocument();

  const field = await codeField();
  await user.type(field, 'k7m2p{Enter}');
  expect(await screen.findByText(/^This is not the code of a label/)).toBeInTheDocument();
  expect(field).toHaveFocus();
  expect(api.sent(CONFIRM)).toEqual([]);

  await user.type(field, ' 9xq4t{Enter}');
  await waitFor(() => expect(address()).toBe(`/inspections/${PLACE_WORK}`));
  expect(api.sent(CONFIRM)).toEqual([{ code: LABEL_CODE }]);
});

test('the label of another place is refused, and the place stays the next one', async () => {
  const api = server(cleaningServer().routes);
  const { user, address } = await openApp(PAGE, api);
  const field = await codeField();
  await user.type(field, `${REVOKED_CODE}{Enter}`);
  await expectAlert('This is not the label of this place. Go to the place and scan its label.');
  expect(api.sent(CONFIRM)).toEqual([{ code: REVOKED_CODE }]);
  expect(address()).toBe(PAGE);
  expect(field).toHaveValue(REVOKED_CODE);
  expect(screen.getByText('0 of 3 places cleaned')).toBeInTheDocument();
});

test('a place that was begun is gone on with, and needs no label again', async () => {
  const { routes } = cleaningServer();
  const details = routes[`GET ${ONE}`] as () => { checkpoints: { stop: object }[] };
  await openApp(PAGE, server({ [`GET ${ONE}`]: () => {
    const round = details();
    const [first, ...others] = round.checkpoints;
    const stop = { ...first?.stop, inspectionId: PLACE_WORK, inspectionStatus: 'Open', canOpen: false, canSettle: false };
    return { ...round, checkpoints: [{ ...first, stop }, ...others] };
  } }));
  expect(await screen.findByRole('link', { name: 'Go on with this place' })).toHaveAttribute('href', `/inspections/${PLACE_WORK}`);
  expect((await places()).getByText('In progress')).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Code of the label/ })).not.toBeInTheDocument();
});

test('with two of three places cleaned the round is not complete', async () => {
  const { routes, handIn } = cleaningServer();
  handIn(FIRST_PLACE.stop.id);
  handIn(SECOND_PLACE.stop.id);
  const { user } = await openApp(PAGE, server(routes));
  expect(await screen.findByText('2 of 3 places cleaned')).toBeInTheDocument();
  expect((await places()).getAllByText('Cleaned')).toHaveLength(2);
  expect(screen.queryByRole('button', { name: 'Check the round' })).not.toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Leave this place out' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'A meeting');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('This round is not complete: 2 of 3 places were cleaned.')).toBeInTheDocument();
  expect(screen.getByText('Not complete')).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Next place' })).not.toBeInTheDocument();
  // The place that was left out comes back in a round of its own.
  expect(screen.getByRole('link', { name: 'Make-up round for the places that were left out' })).toHaveAttribute('href', `/cleaning/rounds/${MAKE_UP.id}`);
});

test('a place is left out only with a reason, and then the next one comes', async () => {
  const api = server(cleaningServer().routes);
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
  const list = await places();
  expect(await list.findByText('Left out')).toBeInTheDocument();
  expect(list.getByText('The door is locked.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Begin with this code' })).toBeInTheDocument();
});

test('a refused step keeps the reason and shows what the server said', async () => {
  const api = server({ [LEAVE_OUT]: () => problem(409, 'inspection_round.not_next') });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Leave this place out' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'No time');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Settle the checkpoints in their order. Load the round again.');
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('No time');
});

test('whoever is not named at the place sees whom the round waits for', async () => {
  const { routes } = cleaningServer();
  const details = routes[`GET ${ONE}`] as () => { checkpoints: { stop: object }[] };
  await openApp(PAGE, server({ [`GET ${ONE}`]: () => {
    const round = details();
    return { ...round, checkpoints: round.checkpoints.map((one) => ({ ...one, stop: { ...one.stop, canOpen: false, canSettle: false } })) };
  } }));
  expect(await screen.findByText('This place waits for Can Demir.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Begin with this code' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Leave this place out' })).not.toBeInTheDocument();
});

test('a supervisor accepts a complete round, once', async () => {
  const api = server(cleanedRound());
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByText('Waits for the check')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Check the round' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(CHECK)).toEqual([]);

  await user.click(dialog.getByRole('radio', { name: /^Accepted/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(CHECK)).toEqual([{ verdict: 'Accepted', reason: null, checkpointIds: [] }]);
  expect(await screen.findByText('Checked by Ada Yılmaz, ', { exact: false })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Check the round' })).not.toBeInTheDocument();
});

test('places come back to be cleaned again only when they are chosen and the reason is said', async () => {
  const api = server(cleanedRound());
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Check the round' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('radio', { name: /^Clean again/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(CHECK)).toEqual([]);

  await user.click(dialog.getByRole('checkbox', { name: /^2\. / }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The floor is sticky.');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(CHECK)).toEqual([{ verdict: 'CleanAgain', reason: 'The floor is sticky.', checkpointIds: [SECOND_PLACE.stop.id] }]);
  expect(await screen.findByRole('link', { name: 'Round for the places to clean again' })).toBeInTheDocument();
  expect(screen.getByText('The floor is sticky.')).toBeInTheDocument();
});

test('whoever cleaned in the round is offered no check', async () => {
  await openApp(PAGE, server(cleanedRound(false)));
  expect(await screen.findByText('Waits for the check')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Check the round' })).not.toBeInTheDocument();
});

test('a nonconformity leads to its photos and to its one follow-up work', async () => {
  const { routes, handIn } = cleaningServer();
  handIn(FIRST_PLACE.stop.id, true);
  handIn(SECOND_PLACE.stop.id);
  await openApp(PAGE, server(routes));
  const list = await places();
  expect(list.getByText('Cleaned, with a nonconformity')).toBeInTheDocument();
  const [work, ...others] = list.getAllByRole('link', { name: /^Follow-up work: / });
  expect(work).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(others).toEqual([]);
  expect(list.getAllByRole('link', { name: /^Photos and answers: / })).toHaveLength(2);
});

test('a make-up round leads back to the round that it came out of', async () => {
  const { user, address } = await openApp('/cleaning/rounds', server());
  const table = within(await screen.findByRole('table', { name: 'Cleaning rounds' }));
  const [, makeUp] = table.getAllByRole('link', { name: 'Laboratory cleaning' });
  await user.click(makeUp as HTMLElement);
  await waitFor(() => expect(address()).toBe(`/cleaning/rounds/${MAKE_UP.id}`));
  expect(await screen.findByRole('link', { name: 'The round before' })).toHaveAttribute('href', PAGE);
});

test('the work of a place leads back to its round of cleaning', async () => {
  const work = inspectionServer({ item: { ...OPEN, id: PLACE_WORK, work: null, roundId: WAITING_CLEANING.id, isCleaningRound: true } });
  const { user, address } = await openApp(`/inspections/${PLACE_WORK}`, server(work.routes));
  await user.click(await screen.findByRole('link', { name: 'Back to the round' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(await screen.findByRole('heading', { level: 1, name: 'Laboratory cleaning' })).toBeInTheDocument();
});

test('a missed round leads to the one that the system made instead', async () => {
  const { routes } = cleaningServer({ item: MISSED_CLEANING });
  const one = `GET ${CLEANING_ROUNDS}/${MISSED_CLEANING.id}`;
  const missed = { ...(routes[one] as () => object)(), makeUpRoundId: MAKE_UP.id };
  await openApp(`/cleaning/rounds/${MISSED_CLEANING.id}`, server({ [one]: () => missed }));
  expect(await screen.findByText(/A make-up round for all its places takes its place\.$/)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Make-up round for the whole round' })).toHaveAttribute('href', `/cleaning/rounds/${MAKE_UP.id}`);
});

test('a round that the system made says why', async () => {
  const { routes } = cleaningServer({ item: { ...MAKE_UP, repeats: 'NotStarted', repeatsRoundId: MISSED_CLEANING.id } });
  await openApp(`/cleaning/rounds/${MAKE_UP.id}`, server(routes));
  expect(await screen.findByText('Make-up round, because nobody began the earlier one')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'The round before' })).toHaveAttribute('href', `/cleaning/rounds/${MISSED_CLEANING.id}`);
});

test('a missed round cannot begin any more and says what to do', async () => {
  await openApp(`/cleaning/rounds/${MISSED_CLEANING.id}`, server());
  expect(await screen.findByText(/^Nobody began this round in time, so it cannot be done any more/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Begin with this code' })).not.toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Laboratory cleaning' })).toHaveAttribute('href', `/cleaning/programs/${MORNING_CLEANING.id}`);
});

test('the programs say how often their rounds come and when next', async () => {
  const { user } = await openApp('/cleaning/rounds', server());
  await user.click(await screen.findByRole('link', { name: 'Cleaning programs' }));
  await screen.findByRole('heading', { level: 1, name: 'Cleaning programs' });
  const row = await rowOf('Laboratory cleaning');
  expect(row.getByText('Active')).toBeInTheDocument();
  expect(row.getByText('Jan 5, 2027, 9:00 AM')).toBeInTheDocument();
  expect((await rowOf('Night cleaning')).getByText('Paused')).toBeInTheDocument();
});
