// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, WHOLE_ORGANIZATION } from '../../../test/people';
import { CAUSE, CHECKS, evaluate, FORM, LEAKS, PRESSURE, PROCEDURES, procedureServer, PUMP_ROUND, versionIdOf } from '../../../test/procedures';
import { FAILED_STEP, READ } from '../../../test/translations';
import type { TranslationItem } from '../translations/translations';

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
  await waitFor(() => expect(check).not.toHaveAttribute('aria-disabled'));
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
  await waitFor(() => expect(server.sent(READ)).toHaveLength(1));
  const writes = server.calls.map(({ route }) => route).filter((route) => !route.startsWith('GET'));
  // The other one only reads the translation of this version.
  expect(new Set(writes)).toEqual(new Set([READ, `POST ${ONE}/versions/1/preview`]));
});

test('a published version is shown in its approved translation, and what is tried stays through its arrival', async () => {
  const part = (partId: string, original: Record<string, string>, texts: Record<string, string>): TranslationItem => ({
    ...FAILED_STEP, id: versionIdOf(1), partId, language: 'de', state: 'Reviewed', code: null, original, texts,
  });
  let arrive: (items: TranslationItem[]) => void = () => undefined;
  const server = library(READER).on({ [READ]: () => new Promise((resolve) => { arrive = resolve; }) });
  const { user } = await openApp(`${PAGE}?version=1`, server);
  await user.click(await screen.findByRole('radio', { name: 'Yes' }));
  const cause = await screen.findByRole('textbox', { name: /Where does it leak/ });
  await user.type(cause, 'At the seal');
  await waitFor(() => expect(server.sent(READ)).toEqual([{ items: [{ kind: 'Instruction', id: versionIdOf(1) }], language: 'en' }]));
  arrive([
    part(versionIdOf(1), { title: 'First pump round', description: '' }, { title: 'Erste Pumpenrunde', description: '' }),
    part(LEAKS, { label: 'Does the pump leak?', instructions: 'Look below the seal.' }, { label: 'Leckt die Pumpe?', instructions: 'Unter der Dichtung nachsehen.' }),
    part(CAUSE, { label: 'Where does it leak?' }, { label: 'Wo leckt sie?' }),
  ]);
  expect(await screen.findByRole('textbox', { name: /Wo leckt sie/ })).toBe(cause);
  expect(cause).toHaveValue('At the seal');
  expect(screen.getByText('Unter der Dichtung nachsehen.')).toHaveAttribute('lang', 'de');
  expect(screen.getByText('Erste Pumpenrunde')).toHaveAttribute('lang', 'de');
  await user.click(screen.getByRole('button', { name: 'Show the original' }));
  expect(screen.getByRole('textbox', { name: /Where does it leak/ })).toHaveValue('At the seal');
});

test('a draft stays as it is written and asks for no translation', async () => {
  const server = library();
  await openApp(PAGE, server);
  expect(await screen.findByRole('radio', { name: 'Yes' })).toBeInTheDocument();
  expect(server.sent(READ)).toEqual([]);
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

test('a chosen file and a half-filled place are still there when their field was hidden for a while', async () => {
  const more = ['photo', 'place'] as const;
  const definition: typeof FORM = { sections: [...FORM.sections, { id: 'more', title: 'More', fields: [
    { type: 'photo', id: 'photo', phase: 'Work', label: 'Photo of the leak', contentTypes: ['image/jpeg'], largestBytes: 1000 },
    { type: 'place', id: 'place', phase: 'Work', label: 'Place of the leak' },
  ] }] };
  const server = library(WRITER, { definition }).on({
    [`POST ${ONE}/draft/preview`]: (body) => {
      const known = evaluate(body as Parameters<typeof evaluate>[0]);
      const [leaks, cause] = known.fields;
      return { ...known, fields: [...known.fields, ...more.map((fieldId) => ({ ...leaks, fieldId, isRequired: false, fault: null, isVisible: cause?.isVisible }))] };
    },
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('radio', { name: 'Yes' }));
  await user.upload(await screen.findByLabelText(/^Photo of the leak/, { selector: 'input[type=file]' }), new File(['x'], 'leak.jpg', { type: 'image/jpeg' }));
  await user.type(screen.getByRole('spinbutton', { name: /^Latitude/ }), '41');
  await user.tab();
  await user.click(screen.getByRole('radio', { name: 'No' }));
  await waitFor(() => expect(screen.queryByRole('spinbutton', { name: /^Latitude/ })).not.toBeInTheDocument());
  await user.click(screen.getByRole('radio', { name: 'Yes' }));
  expect(await screen.findByRole('spinbutton', { name: /^Latitude/ })).toHaveValue('41');
  expect(screen.getByText('leak.jpg')).toBeInTheDocument();
});
