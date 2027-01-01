// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { ACCEPTED_RUN, COLD_RUN, INSIGHTS, onChangingRun, onInsights, REJECTED_RUN, WAITING_RUN } from '../../../test/insights';
import { TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';

const ONE = `${INSIGHTS}/${COLD_RUN.id}`;
const CHANGE = `PUT ${ONE}`;
const ACCEPT = `POST ${ONE}/accept`;
const REJECT = `POST ${ONE}/reject`;
const NAMES = { edit: 'Edit the text', reject: 'Reject the explanation', accept: 'Accept as a note' } as const;
const AGAIN = `/insights/new?measurement=${COLD_STORE.measurement.id}&from=2026-10-02&to=2026-12-30`;
const NO_ACTION = /^This makes no work order and no task, closes nothing and changes nothing in the building\./;

const server = (more: Record<string, Handler | Reply> = {}) => onChangingRun(onInsights(onMeasurements(new FakeApi({
  'GET /me': administrator({ permissions: WHOLE_ORGANIZATION }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))), COLD_RUN).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
async function ask({ user }: App, name: string) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name }));
}
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
const expectDecided = async () => {
  await closed();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Explanation' })).toHaveFocus());
  for (const name of Object.values(NAMES)) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }
};

test('the text is edited, and what the machine wrote stays beside it', async () => {
  const api = server();
  const app = await openApp(`/insights/${COLD_RUN.id}`, api);
  const dialog = await ask(app, NAMES.edit);
  const field = dialog.getByRole('textbox', { name: /^Text of the note/ });
  expect(field).toHaveValue(COLD_RUN.text);
  await app.user.clear(field);
  await app.user.type(field, 'The door stood open on Friday.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));

  await closed();
  expect(api.sent(CHANGE)).toEqual([{ version: 2, text: 'The door stood open on Friday.' }]);
  expect(await screen.findByText('You have changed the text. This would be the note:')).toBeInTheDocument();
  expect(screen.getByText('The door stood open on Friday.')).toBeInTheDocument();
  expect(screen.getByText('The door may have stood open.')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: NAMES.edit })).toHaveFocus());
});

test('an empty text is not saved', async () => {
  const api = server();
  const app = await openApp(`/insights/${COLD_RUN.id}`, api);
  const dialog = await ask(app, NAMES.edit);
  await app.user.clear(dialog.getByRole('textbox', { name: /^Text of the note/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(dialog.getByRole('textbox', { name: /^Text of the note/ })).toBeInvalid();
  expect(api.sent(CHANGE)).toEqual([]);
});

test('accepting says first that nothing is done in the building, and leaves a note', async () => {
  const api = server();
  const app = await openApp(`/insights/${COLD_RUN.id}`, api);
  const dialog = await ask(app, NAMES.accept);
  expect(dialog.getByText(NO_ACTION)).toBeInTheDocument();
  expect(dialog.getByText(/^The door may have stood open\./)).toBeInTheDocument();
  expect(api.sent(ACCEPT)).toEqual([]);
  await app.user.click(dialog.getByRole('button', { name: NAMES.accept }));

  await expectDecided();
  expect(api.sent(ACCEPT)).toEqual([{ version: 2 }]);
  expect(screen.getByText('The text was accepted as a note. It stands beside its source.')).toBeInTheDocument();
});

test('rejecting needs a reason, and the reason stays', async () => {
  const api = server();
  const app = await openApp(`/insights/${COLD_RUN.id}`, api);
  const dialog = await ask(app, NAMES.reject);
  await app.user.click(dialog.getByRole('button', { name: NAMES.reject }));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid();
  expect(api.sent(REJECT)).toEqual([]);

  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The door is always closed.');
  await app.user.click(dialog.getByRole('button', { name: NAMES.reject }));
  await expectDecided();
  expect(api.sent(REJECT)).toEqual([{ version: 2, reason: 'The door is always closed.' }]);
  expect(screen.getByText('The explanation was rejected. There is no note.')).toBeInTheDocument();
  expect(screen.getByText('The door is always closed.')).toBeInTheDocument();
});

test('when the data has changed, the dialog leads to a new explanation', async () => {
  const app = await openApp(`/insights/${COLD_RUN.id}`, server({ [ACCEPT]: () => problem(409, 'insight.source_changed') }));
  const dialog = await ask(app, NAMES.accept);
  await app.user.click(dialog.getByRole('button', { name: NAMES.accept }));
  expect(await dialog.findByText('The data has changed. Start a new explanation.')).toBeInTheDocument();
  expect(dialog.getByRole('link', { name: 'Start a new explanation' })).toHaveAttribute('href', AGAIN);
});

test('when somebody has decided already, the dialog loads that decision', async () => {
  let current = COLD_RUN;
  const app = await openApp(`/insights/${COLD_RUN.id}`, server({
    [`GET ${ONE}`]: () => current,
    [ACCEPT]: () => {
      current = { ...REJECTED_RUN, id: COLD_RUN.id };
      return problem(409, 'insight.decided');
    },
  }));
  const dialog = await ask(app, NAMES.accept);
  await app.user.click(dialog.getByRole('button', { name: NAMES.accept }));
  expect(await dialog.findByText('Somebody has already decided about this explanation.')).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByText('The explanation was rejected. There is no note.')).toBeInTheDocument();
  await expectDecided();
});

test.each([
  ['accepted', ACCEPTED_RUN, 'The text was accepted as a note. It stands beside its source.'],
  ['rejected', REJECTED_RUN, 'The explanation was rejected. There is no note.'],
])('a run that is %s cannot be changed, and says how to go on', async (_name, run, text) => {
  await openApp(`/insights/${run.id}`, onInsights(server({ [`GET /orgs/${NORTH.id}/inspections/${run.inspectionId}`]: () => problem(404, 'not_found') })));
  expect(await screen.findByText(text)).toBeInTheDocument();
  expect(screen.getByText('This decision stays. When there is new data, start a new explanation.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Start a new explanation' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: NAMES.accept })).not.toBeInTheDocument();
});

test('nothing can be decided before the answer is there', async () => {
  await openApp(`/insights/${WAITING_RUN.id}`, server());
  expect(await screen.findByText(/^The explanation is being written/)).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Your decision' })).not.toBeInTheDocument();
});
