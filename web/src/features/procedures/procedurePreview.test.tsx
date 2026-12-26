// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, WHOLE_ORGANIZATION } from '../../../test/people';
import { CHECKS, LEAKS, PRESSURE, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';

const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const PAGE = `/procedures/${PUMP_ROUND.id}/preview`;
const WRITER = account({ permissions: WHOLE_ORGANIZATION });
const READER = account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }] });

const library = (person = WRITER, start: Parameters<typeof procedureServer>[0] = {}) => new FakeApi({ 'GET /me': person, ...procedureServer(start).routes });

test('an answer shows the field that depends on it, as the server has evaluated it', async () => {
  const server = library();
  const { user } = await openApp(PAGE, server);
  expect(await screen.findByRole('group', { name: 'During the work' })).toBeInTheDocument();
  expect(screen.getByRole('group', { name: 'At the hand-over' })).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /Where does it leak/ })).not.toBeInTheDocument();
  await user.click(screen.getByRole('radio', { name: 'Yes' }));
  expect(await screen.findByRole('textbox', { name: /Where does it leak/ })).toBeInTheDocument();
  expect(server.sent(`POST ${ONE}/draft/preview`)).toEqual([{ answers: [] }, { answers: [{ type: 'boolean', fieldId: LEAKS, value: true }] }]);
  await user.click(screen.getByRole('radio', { name: 'No' }));
  await waitFor(() => expect(screen.queryByRole('textbox', { name: /Where does it leak/ })).not.toBeInTheDocument());
});

test('a value outside the expected range is only marked', async () => {
  const server = library();
  const { user } = await openApp(PAGE, server);
  await user.type(await screen.findByRole('spinbutton', { name: /Pressure/ }), '9');
  await user.tab();
  expect((await screen.findAllByText('Outside the expected range.')).length).toBeGreaterThan(0);
  expect(server.sent(`POST ${ONE}/draft/preview`).at(-1)).toEqual({ answers: [{ type: 'number', fieldId: PRESSURE, value: 9 }] });
});

test('missing answers are named after the check, and starting over clears the form', async () => {
  const { user } = await openApp(PAGE, library());
  const check = await screen.findByRole('button', { name: 'Check answers' });
  await waitFor(() => expect(check).toBeEnabled());
  expect(screen.queryByText('An answer is required.')).not.toBeInTheDocument();
  await user.click(check);
  expect((await screen.findAllByText('An answer is required.')).length).toBeGreaterThan(0);
  expect(screen.getByText('1 field still needs a correct answer.')).toBeInTheDocument();
  await user.click(screen.getByRole('radio', { name: 'No' }));
  expect(await screen.findByText('Everything required is answered.')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Start over' }));
  expect(await screen.findByRole('radio', { name: 'No' })).not.toBeChecked();
});

test('a published version is evaluated as that version, and nothing but the preview is sent', async () => {
  const server = library(READER);
  await openApp(`${PAGE}?version=1`, server);
  expect(await screen.findByRole('heading', { name: 'Phone preview of First pump round' })).toBeInTheDocument();
  expect(await screen.findByRole('radio', { name: 'Yes' })).toBeInTheDocument();
  const writes = server.calls.map(({ route }) => route).filter((route) => !route.startsWith('GET'));
  expect(new Set(writes)).toEqual(new Set([`POST ${ONE}/versions/1/preview`]));
});

test('a person who may not see drafts gets the newest version', async () => {
  const server = library(READER);
  await openApp(PAGE, server);
  expect(await screen.findByRole('radio', { name: 'Yes' })).toBeInTheDocument();
  expect(server.asked(`GET ${ONE}/draft`)).toEqual([]);
  expect(server.sent(`POST ${ONE}/versions/2/preview`)).toHaveLength(1);
});

test('a draft with faults leads to the editor instead', async () => {
  const server = library(WRITER, { check: () => [{ kind: 'NoText', sectionId: CHECKS }] });
  await openApp(PAGE, server);
  expect(await screen.findByText('The draft has 1 fault. Put it right to try the form out.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Show the faults' })).toHaveAttribute('href', `/procedures/${PUMP_ROUND.id}/edit`);
  expect(server.sent(`POST ${ONE}/draft/preview`)).toEqual([]);
});
