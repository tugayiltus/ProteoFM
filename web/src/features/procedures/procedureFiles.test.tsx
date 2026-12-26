// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem } from '../../../test/fakeApi';
import { chosenFile, CLIP, MANUAL, PHOTO } from '../../../test/files';
import { BORA } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { CHECKS, FORM, PRESSURE, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { listOf } from '../../../test/queries';
import type { components } from '../../api/schema';

type Schemas = components['schemas'];
type Definition = Schemas['ProcedureDefinition'];

const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const DRAFT = `PUT ${ONE}/draft`;
const PICTURE = 'c0000000-0000-7000-8000-000000000001';

const withPressure = (more: Partial<Schemas['ProcedureField']>): Definition => ({
  sections: FORM.sections.map((section) => ({
    ...section, fields: section.fields.map((field) => (field.id === PRESSURE ? { ...field, ...more } as typeof field : field)),
  })),
});
const withPicture = (fileId: string): Definition => ({
  sections: FORM.sections.map((section) => (section.id === CHECKS
    ? { ...section, fields: [...section.fields, { type: 'picture', id: PICTURE, phase: 'Work', label: 'The seal from below', fileId }] }
    : section)),
});

async function openEditor(start: Parameters<typeof procedureServer>[0] = {}, routes: ConstructorParameters<typeof FakeApi>[0] = {}) {
  const library = procedureServer(start);
  const server = new FakeApi({
    'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
    ...library.routes,
    [`GET /orgs/${NORTH.id}/members`]: { items: [BORA], total: 1 },
    [`GET /orgs/${NORTH.id}/assets`]: { items: [BOOSTER], total: 1 },
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: BOOSTER,
    ...routes,
  });
  const app = await openApp(`/procedures/${PUMP_ROUND.id}/edit`, server);
  await screen.findByRole('list', { name: 'Sections' });
  await screen.findByText(/^Files: /);
  const sentFields = () => (server.sent(DRAFT) as Schemas['ProcedureDraftChange'][]).at(-1)?.definition.sections.flatMap(({ fields }) => fields) ?? [];
  return { ...app, library, server, sentFields };
}

const openField = async (user: UserEvent, name: RegExp) => {
  await user.click(within(screen.getByRole('list', { name: 'Fields of the section' })).getByRole('button', { name }));
};
const choose = async (user: UserEvent, name: RegExp, option: string) => {
  const selector = screen.getByRole('combobox', { name });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
};
const save = (user: UserEvent) => user.click(screen.getByRole('button', { name: 'Save' }));
const attachments = () => within(screen.getByRole('list', { name: 'Files of the procedure' }));

test('the limits are said before the upload, and a video becomes a file of the procedure', async () => {
  const { user, library, server } = await openEditor();
  server.on({ [`POST ${ONE}/files`]: () => {
    library.state.files = [CLIP];
    return CLIP;
  } });
  expect(screen.getByText('Files: 0 of at most 100. The files of published versions count too.')).toBeInTheDocument();
  expect(screen.getByText(/^JPEG, PNG, WebP, PDF or MP4, at most 20/)).toBeInTheDocument();
  await user.upload(screen.getByLabelText(/^Picture, document or video/, { selector: 'input[type=file]' }), chosenFile('bleeding.mp4', 'video/mp4'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByText('The file is saved.')).toBeInTheDocument();
  expect(await attachments().findByRole('link', { name: 'bleeding.mp4' })).toBeInTheDocument();
  const [call] = server.calls.filter(({ route }) => route === `POST ${ONE}/files`);
  expect(call?.query).toBe('name=bleeding.mp4');
  expect(call?.body).toEqual({ type: 'video/mp4', text: 'pixels' });
  expect(call?.headers.get('Idempotency-Key')).toBeTruthy();
});

test('a file shows the state of its check, and cannot be opened before its end', async () => {
  await openEditor({ files: [{ ...PHOTO, scanState: 'Waiting' }, { ...MANUAL, scanState: 'Refused' }] });
  expect(attachments().queryByRole('link')).not.toBeInTheDocument();
  expect(attachments().getAllByText(/check/i)).not.toHaveLength(0);
});

test('a full procedure takes no more files', async () => {
  const files = Array.from({ length: 100 }, (_, index) => ({ ...MANUAL, id: `${MANUAL.id}${index}`, name: `${index}.pdf` }));
  await openEditor({ files });
  expect(screen.getByText(/^No more files fit/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Upload' })).not.toBeInTheDocument();
});

test('the limit of the server is explained too', async () => {
  const { user } = await openEditor({}, { [`POST ${ONE}/files`]: () => problem(409, 'procedure.too_many_files') });
  await user.upload(screen.getByLabelText(/^Picture, document or video/, { selector: 'input[type=file]' }), chosenFile('manual.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByText('This procedure already has 100 files.')).toBeInTheDocument();
});

test('a file goes only after a question, and one that a step shows is not offered for it', async () => {
  const { user, library, server } = await openEditor({ definition: withPressure({ documentId: MANUAL.id }), files: [PHOTO, MANUAL] });
  server.on({ [`DELETE ${ONE}/files/${PHOTO.id}`]: () => {
    library.state.files = [MANUAL];
    return undefined;
  } });
  expect(attachments().getByText('Used in: Pressure')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Delete manual.pdf' })).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Delete pump.jpg' }));
  const question = await screen.findByRole('alertdialog');
  expect(server.calls.some(({ route }) => route.startsWith('DELETE'))).toBe(false);
  await user.click(within(question).getByRole('button', { name: 'Delete pump.jpg' }));
  await waitFor(() => expect(attachments().queryByText('pump.jpg')).not.toBeInTheDocument());
});

test('a file of a published version stays, and the page says why', async () => {
  const { user } = await openEditor({ files: [PHOTO] }, { [`DELETE ${ONE}/files/${PHOTO.id}`]: () => problem(409, 'procedure.file_in_use') });
  await user.click(screen.getByRole('button', { name: 'Delete pump.jpg' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete pump.jpg' }));
  expect(await screen.findByText('This file is in use in the draft or in a published version.')).toBeInTheDocument();
  expect(attachments().getByText('pump.jpg')).toBeInTheDocument();
});

test('a picture takes only pictures, and cannot be required', async () => {
  const { user, sentFields } = await openEditor({ files: [PHOTO, MANUAL, CLIP] });
  await choose(user, /^Kind of the new field/, 'Picture');
  await user.click(screen.getByRole('button', { name: 'Add field' }));
  expect(screen.queryByRole('checkbox', { name: 'Required' })).not.toBeInTheDocument();
  expect(screen.queryByRole('group', { name: 'Required when' })).not.toBeInTheDocument();
  await user.type(screen.getByRole('textbox', { name: /^Question or label/ }), 'The seal from below');
  const selector = screen.getByRole('combobox', { name: /^Picture/ });
  await user.click(selector);
  const names = (await listOf(selector).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual(['pump.jpg']);
  await user.click(listOf(selector).getByRole('option', { name: 'pump.jpg', hidden: true }));
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(sentFields().at(-1)).toMatchObject({ type: 'picture', label: 'The seal from below', fileId: PHOTO.id });
});

test('a step gets a note, an address in its plain form, a document, a video and a role', async () => {
  const { user, sentFields } = await openEditor({ files: [PHOTO, MANUAL, CLIP] });
  await openField(user, /^Pressure/);
  await user.type(screen.getByRole('textbox', { name: /^Note/ }), 'Close the valve first.');
  const address = screen.getByRole('textbox', { name: /^Web address/ });
  await user.type(address, 'https://münchen.test/größe');
  await user.tab();
  expect(address).toHaveValue('https://xn--mnchen-3ya.test/gr%C3%B6%C3%9Fe');
  await choose(user, /^Document/, 'manual.pdf');
  await choose(user, /^Video/, 'bleeding.mp4');
  await choose(user, /^Responsible/, 'Technician');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(sentFields().find(({ id }) => id === PRESSURE)).toMatchObject({
    note: 'Close the valve first.', webAddress: 'https://xn--mnchen-3ya.test/gr%C3%B6%C3%9Fe', documentId: MANUAL.id, videoId: CLIP.id,
    responsibleRole: 'Technician', responsibleId: null,
  });
});

test('a text that is no address stays as it was typed, with the fault of the server', async () => {
  const { user, sentFields } = await openEditor({
    check: ({ sections }) => (sections[0]?.fields.some(({ webAddress }) => webAddress) ? [{ kind: 'WrongAddress', fieldId: PRESSURE }] : []),
  });
  await openField(user, /^Pressure/);
  await user.type(screen.getByRole('textbox', { name: /^Web address/ }), 'münchen.test');
  await save(user);
  await waitFor(() => expect(sentFields().find(({ id }) => id === PRESSURE)?.webAddress).toBe('münchen.test'));
  expect(screen.getByRole('textbox', { name: /^Web address/ })).toHaveValue('münchen.test');
  expect(await within(screen.getByRole('list', { name: 'Faults' })).findByText('Pressure')).toBeInTheDocument();
});

test('a person and an asset can be chosen for a step, and the person replaces the role', async () => {
  const { user, sentFields } = await openEditor({ definition: withPressure({ responsibleRole: 'Planner' }) });
  await openField(user, /^Pressure/);
  await choose(user, /^Responsible/, 'A certain person');
  await user.type(screen.getByRole('combobox', { name: /^Responsible person/ }), 'Bora');
  await user.click(await screen.findByRole('option', { name: /Bora Kaya/, hidden: true }));
  await user.type(screen.getByRole('combobox', { name: /^Asset/ }), 'Boo');
  await user.click(await screen.findByRole('option', { name: /Booster pump/, hidden: true }));
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(sentFields().find(({ id }) => id === PRESSURE)).toMatchObject({ responsibleRole: null, responsibleId: BORA.id, assetId: BOOSTER.id });
});

test('a fault of a file goes away by itself when its check has ended', async () => {
  const waiting = { ...PHOTO, scanState: 'Waiting' as const };
  const { library } = await openEditor({
    definition: withPicture(PHOTO.id),
    files: [waiting],
    check: () => (library.state.files[0]?.scanState === 'Clean' ? [] : [{ kind: 'FileNotClean', fieldId: PICTURE }]),
  });
  expect(within(screen.getByRole('list', { name: 'Faults' })).getByText('The seal from below')).toBeInTheDocument();
  library.state.files = [PHOTO];
  // The page asks for the state of the files every five seconds.
  await waitFor(() => expect(screen.queryByRole('list', { name: 'Faults' })).not.toBeInTheDocument(), { timeout: 10_000 });
}, 20_000);
