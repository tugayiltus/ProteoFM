// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  COPIED_ANSWER, EMPTY_ANSWER, FAILED_ANSWER, FITTING, FITTING_MANUALS, OFF_ANSWER, OIL_STEP, onManuals, READ_MANUAL, SEAL_STEP, SUGGESTIONS,
  THIRD_EDITION, WAITING_ANSWER, WITHDRAWN_MANUAL,
} from '../../../test/manuals';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PROCEDURES, PUMP_ROUND } from '../../../test/procedures';
import { chooseEntry } from '../../../test/queries';
import type { Permission } from '../../api/session';

const FILES_PAGE = `/assets/${BOOSTER.id}?tab=files`;
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const server = (more: Record<string, Handler | Reply> = {}) => onManuals(new FakeApi({
  'GET /me': may('ViewAssets', 'ManageWorkOrders'),
  [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: BOOSTER,
  [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}/files`]: { items: [], total: 0 },
})).on(more);
const pageOf = ({ id }: { id: string }) => `/manual-suggestions/${id}`;
const ask = () => screen.findByRole('button', { name: 'Suggest steps' });
const lost = () => {
  throw new TypeError('The connection is lost');
};

test('an asset shows its manual, and the question for steps opens the answer', async () => {
  const api = server({ [`POST ${SUGGESTIONS}`]: () => Response.json(READ_MANUAL, { status: 201 }) });
  const { user, address } = await openApp(FILES_PAGE, api);

  const manuals = within(await screen.findByRole('table', { name: 'Manuals' }));
  expect(manuals.getByRole('link', { name: 'NW 40 service manual (3)' })).toBeInTheDocument();
  // One manual leaves nothing to choose.
  expect(screen.queryByRole('combobox', { name: /^Manual for the steps/ })).not.toBeInTheDocument();

  await user.click(await ask());
  await waitFor(() => expect(address()).toBe(pageOf(READ_MANUAL)));
  expect(api.sent(`POST ${SUGGESTIONS}`)).toEqual([{ assetId: BOOSTER.id, manualId: THIRD_EDITION.id, language: 'en' }]);
  expect(await screen.findByRole('heading', { level: 1, name: 'Steps from the manual' })).toBeInTheDocument();
});

test.each([
  ['manual.asset_without_model', 'This asset has no manufacturer or no model. Add both first.'],
  ['manual.none_fits', 'There is no manual of exactly this manufacturer and model.'],
  ['manual.not_in_force', 'This manual is not in force.'],
])('an asset without a manual says why: %s', async (reason, text) => {
  await openApp(FILES_PAGE, server({ [`GET ${FITTING}`]: { ...FITTING_MANUALS, reason, manuals: [] } }));

  expect(await screen.findByText('No steps can be suggested')).toBeInTheDocument();
  expect(screen.getByText(text)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Suggest steps' })).not.toBeInTheDocument();
});

test('a manual whose file is still being checked is shown and cannot be asked yet', async () => {
  const waiting = { ...THIRD_EDITION, file: THIRD_EDITION.file && { ...THIRD_EDITION.file, scanState: 'Waiting' } };
  await openApp(FILES_PAGE, server({ [`GET ${FITTING}`]: { ...FITTING_MANUALS, reason: 'manual.file_not_ready', manuals: [waiting] } }));

  expect(await screen.findByText('The file of this manual is missing or not checked yet.')).toBeInTheDocument();
  expect(screen.getByRole('table', { name: 'Manuals' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Suggest steps' })).not.toBeInTheDocument();
});

test('with two manuals a person says which one is read', async () => {
  const other = { ...THIRD_EDITION, id: SEAL_STEP.id, title: 'NW 40 wiring guide' };
  const api = server({
    [`GET ${FITTING}`]: { ...FITTING_MANUALS, manuals: [THIRD_EDITION, other] },
    [`POST ${SUGGESTIONS}`]: () => Response.json(READ_MANUAL, { status: 201 }),
  });
  const { user } = await openApp(FILES_PAGE, api);

  await user.click(await screen.findByRole('combobox', { name: /^Manual for the steps/ }));
  await user.click(await screen.findByRole('option', { name: 'NW 40 wiring guide (3)', hidden: true }));
  await user.click(await ask());

  await waitFor(() => expect(api.sent(`POST ${SUGGESTIONS}`)).toMatchObject([{ manualId: other.id }]));
});

test('a person without the right to plan sees the manuals and cannot ask', async () => {
  await openApp(FILES_PAGE, server({ 'GET /me': may('ViewAssets') }));

  await screen.findByRole('table', { name: 'Manuals' });
  expect(screen.queryByRole('button', { name: 'Suggest steps' })).not.toBeInTheDocument();
});

test('a manual that ended meanwhile is said, and the list is read again', async () => {
  let current: Reply = FITTING_MANUALS;
  let letGo = () => {};
  // The page moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const api = server({
    [`GET ${FITTING}`]: () => current,
    [`POST ${SUGGESTIONS}`]: async () => {
      await gate;
      current = { ...FITTING_MANUALS, reason: 'manual.not_in_force', manuals: [] };
      return problem(409, 'manual.not_in_force');
    },
  });
  const { user } = await openApp(FILES_PAGE, api);
  const button = await ask();
  await user.click(button);
  await waitFor(() => expect(button).toHaveAttribute('aria-busy', 'true'));
  letGo();

  await expectAlert('This manual is not in force.');
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Suggest steps' })).not.toBeInTheDocument());
  // The button is gone, so the focus needs another place.
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('after a lost answer the same question is not asked twice', async () => {
  let tries = 0;
  const api = server({
    [`POST ${SUGGESTIONS}`]: () => {
      tries += 1;
      return tries === 1 ? lost() : problem(409, 'idempotency.replayed');
    },
  });
  const { user } = await openApp(FILES_PAGE, api);
  await user.click(await ask());
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();

  await user.click(await ask());
  expect(await screen.findByText(/^The server got the question, but its answer was lost/)).toBeInTheDocument();
  const keys = api.calls.filter(({ route }) => route === `POST ${SUGGESTIONS}`).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toHaveLength(2);
  expect(new Set(keys).size).toBe(1);
});

test('every step names its edition, its page and its quote, and says that nobody compared it', async () => {
  const checked = { ...SEAL_STEP, isQuoteChecked: true };
  await openApp(pageOf(READ_MANUAL), server({ [`GET ${SUGGESTIONS}/${READ_MANUAL.id}`]: { ...READ_MANUAL, steps: [OIL_STEP, checked] } }));

  expect(await screen.findByText('2 steps found')).toBeInTheDocument();
  const [oil, seal] = within(screen.getByRole('list', { name: 'Suggested steps' })).getAllByRole('listitem').map((item) => within(item));
  expect(oil?.getByText('Check the oil level')).toBeInTheDocument();
  expect(oil?.getByText('Stop the pump first.')).toBeInTheDocument();
  expect(oil?.getByText('Edition 3, page 12')).toBeInTheDocument();
  expect(oil?.getByText('Check the oil level every week.')).toBeInTheDocument();
  expect(oil?.getByText('Nobody has compared this quote with the manual.')).toBeInTheDocument();
  expect(seal?.getByText('The quote was found on this page of the manual.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the manual' })).toHaveAttribute('href', expect.stringMatching(/\/content$/) as string);
  expect(screen.getByRole('link', { name: 'Files of the asset' })).toHaveAttribute('href', FILES_PAGE);
});

test.each([
  ['the server still reads', WAITING_ANSWER, 'The server is reading the manual. This can take a few minutes.'],
  ['the help is off', OFF_ANSWER, 'No steps are suggested: this help is turned off in your organization.'],
  ['it failed', FAILED_ANSWER, 'The steps could not be read, or the manual ended meanwhile. Ask again from the asset.'],
  ['no step could be shown', EMPTY_ANSWER, 'The manual has no step that can be shown with its page and quote.'],
])('without steps the page says why: %s', async (_name, answer, text) => {
  await openApp(pageOf(answer), server());

  expect(await screen.findByText(text)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the manual' })).toBeInTheDocument();
  expect(screen.queryByRole('list', { name: 'Suggested steps' })).not.toBeInTheDocument();
});

test('a suggestion that is not there says so', async () => {
  await openApp(pageOf(READ_MANUAL), server({ [`GET ${SUGGESTIONS}/${READ_MANUAL.id}`]: problem(404, 'not_found') }));

  await expectAlert('This item does not exist any more.');
});

const COPY = `POST ${SUGGESTIONS}/${READ_MANUAL.id}/copy`;
const COPIED = { procedureId: PUMP_ROUND.id, procedureVersion: 8, fieldIds: [SEAL_STEP.id] };
const PLANNER = may('ViewAssets', 'ManageWorkOrders', 'ManageCategories');

/** A person who may copy, and a server that remembers whether the steps were copied. */
function copyServer(answer: Handler, more: Record<string, Handler | Reply> = {}) {
  let isCopied = false;
  return server({
    'GET /me': PLANNER,
    [`GET ${SUGGESTIONS}/${READ_MANUAL.id}`]: () => (isCopied ? { ...COPIED_ANSWER, id: READ_MANUAL.id } : READ_MANUAL),
    [COPY]: (body, path) => {
      const reply = answer(body, path);
      isCopied = reply === COPIED;
      return reply;
    },
    ...more,
  });
}
const copy = () => screen.getByRole('button', { name: 'Copy into the draft' });

test('chosen steps start a new draft, and the page says that nothing is published', async () => {
  const api = copyServer(() => COPIED);
  const { user } = await openApp(pageOf(READ_MANUAL), api);

  const oil = await screen.findByRole('checkbox', { name: 'Check the oil level' });
  const seal = screen.getByRole('checkbox', { name: 'Look at the seal' });
  expect(oil).not.toBeChecked();
  expect(seal).not.toBeChecked();

  await user.click(copy());
  // The words stand at the list and again in a live region.
  expect((await screen.findAllByText('Choose at least one step.')).length).toBeGreaterThan(0);
  await waitFor(() => expect(oil).toHaveFocus());
  expect(api.sent(COPY)).toEqual([]);

  await user.click(seal);
  await user.type(screen.getByRole('textbox', { name: /^Title/ }), 'NW 40 yearly');
  await user.type(screen.getByRole('textbox', { name: /^Code/ }), 'NW-1');
  await user.click(copy());

  expect(await screen.findByText('The chosen steps are in a draft.')).toBeInTheDocument();
  expect(screen.getByText(/^Nothing is published\./)).toBeInTheDocument();
  expect(api.sent(COPY)).toEqual([{ version: READ_MANUAL.version, stepIds: [SEAL_STEP.id], code: 'NW-1', title: 'NW 40 yearly' }]);
  expect(screen.getByRole('link', { name: 'Open the draft' })).toHaveAttribute('href', `/procedures/${PUMP_ROUND.id}/edit`);
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('chosen steps go into the draft of a procedure, in the order of the manual and with its newest version', async () => {
  let version = PUMP_ROUND.version;
  const api = copyServer(() => {
    if (version === PUMP_ROUND.version) {
      version += 1;
      return problem(409, 'version.conflict');
    }
    return COPIED;
  }, {
    [`GET ${PROCEDURES}`]: { items: [PUMP_ROUND], total: 1 },
    [`GET ${PROCEDURES}/${PUMP_ROUND.id}`]: () => ({ ...PUMP_ROUND, version }),
  });
  const { user } = await openApp(pageOf(READ_MANUAL), api);

  await user.click(await screen.findByRole('checkbox', { name: 'Look at the seal' }));
  await user.click(screen.getByRole('checkbox', { name: 'Check the oil level' }));
  await user.click(screen.getByRole('radio', { name: 'The draft of an existing procedure' }));
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  await user.click(copy());
  await expectAlert('The draft or the suggestion has changed meanwhile and was read again. Check your choice and copy once more.');
  await waitFor(() => expect(api.asked(`GET ${PROCEDURES}/${PUMP_ROUND.id}`).length).toBeGreaterThan(1));

  // Nothing that was chosen is lost.
  await user.click(copy());
  expect(await screen.findByText('The chosen steps are in a draft.')).toBeInTheDocument();
  expect(api.sent(COPY)).toEqual([PUMP_ROUND.version, PUMP_ROUND.version + 1].map((procedureVersion) => (
    { version: READ_MANUAL.version, stepIds: [OIL_STEP.id, SEAL_STEP.id], procedureId: PUMP_ROUND.id, procedureVersion }
  )));
});

test('a code that is taken is said, and the chosen steps stay chosen', async () => {
  const api = copyServer(() => problem(409, 'procedure.code_taken'));
  const { user } = await openApp(pageOf(READ_MANUAL), api);
  await user.click(await screen.findByRole('checkbox', { name: 'Check the oil level' }));
  await user.type(screen.getByRole('textbox', { name: /^Title/ }), 'NW 40 yearly');
  await user.type(screen.getByRole('textbox', { name: /^Code/ }), 'PMP-1');
  await user.click(copy());

  await expectAlert('This code is already in use.');
  expect(screen.getByRole('checkbox', { name: 'Check the oil level' })).toBeChecked();
});

test('a person who may ask but not copy reads the steps and hears who can copy them', async () => {
  await openApp(pageOf(READ_MANUAL), server());

  expect(await screen.findByText('Only people who may write procedures for the whole organization can copy steps.')).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'Check the oil level' })).toBeInTheDocument();
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Copy into the draft' })).not.toBeInTheDocument();
});

test('steps of a manual that ended meanwhile are read and not copied', async () => {
  const ended = { ...READ_MANUAL, manual: WITHDRAWN_MANUAL };
  await openApp(pageOf(READ_MANUAL), server({ 'GET /me': PLANNER, [`GET ${SUGGESTIONS}/${READ_MANUAL.id}`]: ended }));

  expect(await screen.findByText('This manual is not in force.')).toBeInTheDocument();
  expect(screen.getByRole('list', { name: 'Suggested steps' })).toBeInTheDocument();
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
});
