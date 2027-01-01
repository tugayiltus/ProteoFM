// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, WHOLE_ORGANIZATION } from '../../../test/people';
import { CAUSE, CHECKS, CLOSING, FORM, LEAKS, OLD_ROUND, PRESSURE, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { chooseEntry, listOf, typeOver } from '../../../test/queries';
import { screenWith } from '../../../test/screens';
import type { components } from '../../api/schema';

type Change = components['schemas']['ProcedureDraftChange'];
type Field = components['schemas']['ProcedureField'];

const READ = `GET ${PROCEDURES}/${PUMP_ROUND.id}/draft`;
const DRAFT = `PUT ${PROCEDURES}/${PUMP_ROUND.id}/draft`;
const PAGE = `/procedures/${PUMP_ROUND.id}`;
const WRITER = account({ permissions: WHOLE_ORGANIZATION });

async function openEditor(start: Parameters<typeof procedureServer>[0] = {}) {
  const library = procedureServer(start);
  const server = new FakeApi({ 'GET /me': WRITER, ...library.routes });
  const app = await openApp(`${PAGE}/edit`, server);
  await screen.findByRole('list', { name: 'Sections' });
  return { ...app, library, server, saved: () => server.sent(DRAFT) as Change[] };
}

const fields = () => within(screen.getByRole('list', { name: 'Fields of the section' }));
const openField = async (user: UserEvent, name: RegExp) => {
  await user.click(fields().getByRole('button', { name }));
};
const choose = async (user: UserEvent, name: string, option: string, part: Pick<typeof screen, 'getByRole'> = screen) => {
  const selector = part.getByRole('combobox', { name: new RegExp(`^${name}`) });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
};
const save = async (user: UserEvent) => {
  await user.click(screen.getByRole('button', { name: 'Save' }));
};
const write = async (user: UserEvent, name: RegExp, text: string) => {
  const input = screen.getByRole('textbox', { name });
  await user.clear(input);
  await user.type(input, text);
};

const CONFLICT = 'Somebody else has saved this draft';
const newTitle = (user: UserEvent, title: string) => write(user, /^Title of the section/, title);

/** Holds a save back until the test lets it go on. */
function heldBack({ library, server }: Pick<Awaited<ReturnType<typeof openEditor>>, 'library' | 'server'>, answer = library.routes[DRAFT] as Handler) {
  let letGo = () => {};
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  server.on({ [DRAFT]: async (body, path) => {
    await gate;
    return answer(body, path);
  } });
  return () => { letGo(); };
}

test('beside the list stands the saved draft to try out, until a field is chosen or something is changed', async () => {
  screenWith('(min-width: 64rem)');
  const { user } = await openEditor();
  expect(await screen.findByRole('button', { name: 'Check answers' })).toBeInTheDocument();
  await openField(user, /^Pressure/);
  expect(screen.queryByRole('button', { name: 'Check answers' })).toBeNull();
  await user.click(within(screen.getByRole('list', { name: 'Sections' })).getByRole('button', { name: /^Checks/ }));
  expect(await screen.findByRole('button', { name: 'Check answers' })).toBeInTheDocument();
  await newTitle(user, 'Other checks');
  expect(screen.queryByRole('button', { name: 'Check answers' })).toBeNull();
  await save(user);
  expect(await screen.findByRole('button', { name: 'Check answers' })).toBeInTheDocument();
});

test('a field of every kind can be added', async () => {
  const { user, saved } = await openEditor();
  const kind = screen.getByRole('combobox', { name: /^Kind of the new field/ });
  await user.click(kind);
  const names = (await listOf(kind).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual([
    'Text', 'Number', 'Checkbox', 'Yes or no', 'One option', 'Several options', 'Score', 'Date', 'Photo', 'Signature', 'Sound recording', 'File', 'Place', 'Barcode',
    'Picture',
  ]);
  await user.click(listOf(kind).getByRole('option', { name: 'One option', hidden: true }));
  await user.click(screen.getByRole('button', { name: 'Add field' }));
  await write(user, /^Question or label/, 'Result');
  await write(user, /^Option 1/, 'Good');
  await write(user, /^Option 2/, 'Bad');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  const [change] = saved();
  expect(change?.version).toBe(7);
  expect(change?.definition.sections[0]?.fields.at(-1)).toMatchObject({
    type: 'singleChoice', phase: 'Work', label: 'Result', options: [{ label: 'Good' }, { label: 'Bad' }],
  });
});

test('instructions, stage, required, limits and the expected range are saved', async () => {
  const { user, saved } = await openEditor();
  await openField(user, /^Pressure/);
  await write(user, /^Instructions/, 'Read the gauge.');
  await choose(user, 'Stage', 'At the start');
  await user.click(screen.getByRole('checkbox', { name: /^Required/ }));
  const highest = screen.getByRole('spinbutton', { name: /^Highest value/ });
  await user.clear(highest);
  await user.type(highest, '20');
  const expected = screen.getByRole('spinbutton', { name: /^Expected to/ });
  await user.clear(expected);
  await user.type(expected, '8');
  await user.tab();
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]?.fields[2]).toMatchObject({
    instructions: 'Read the gauge.', phase: 'Start', isRequired: true, minimum: 0, maximum: 20, expected: { minimum: 2, maximum: 8 },
  });
});

test('nothing is saved while a limit is no number', async () => {
  const { user, saved } = await openEditor();
  await openField(user, /^Pressure/);
  const highest = screen.getByRole<HTMLInputElement>('spinbutton', { name: /^Highest value/ });
  const button = screen.getByRole('button', { name: 'Save' });
  await typeOver(user, highest, '20');
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'));
  await typeOver(user, highest, 'many');
  await waitFor(() => expect(button).toHaveAttribute('aria-disabled', 'true'));
  expect(highest).toBeInvalid();
  await save(user);
  expect(saved()).toEqual([]);

  await typeOver(user, highest, '21');
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'));
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]?.fields[2]).toMatchObject({ maximum: 21 });
});

test('a field that can fail takes the marks of an inspection', async () => {
  const { user, saved } = await openEditor();
  await openField(user, /^Does the pump leak/);
  await user.type(screen.getByRole('spinbutton', { name: /^Weight for the score/ }), '3');
  await user.tab();
  await user.click(screen.getByRole('checkbox', { name: /^Critical/ }));
  await user.click(screen.getByRole('checkbox', { name: /^Needs a photo when it fails/ }));
  await user.click(screen.getByRole('checkbox', { name: /^May be marked as not applicable/ }));
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]?.fields[0]).toMatchObject({ weight: 3, isCritical: true, needsPhotoOnFailure: true, mayBeNotApplicable: true });
});

test('a field offers only the marks that the server takes', async () => {
  const { user } = await openEditor();
  await openField(user, /^Where does it leak/);
  expect(screen.getByRole('checkbox', { name: /^May be marked as not applicable/ })).toBeInTheDocument();
  expect(screen.queryByRole('spinbutton', { name: /^Weight for the score/ })).not.toBeInTheDocument();
  expect(screen.queryByRole('checkbox', { name: /^Critical/ })).not.toBeInTheDocument();
  expect(screen.queryByRole('checkbox', { name: /^Needs a photo when it fails/ })).not.toBeInTheDocument();
});

test('a mark that no longer fits stays, with its fault, until it is taken away', async () => {
  const definition = { sections: FORM.sections.map((section) => ({
    ...section, fields: section.fields.map((field) => (field.id === PRESSURE ? { ...field, isCritical: true } : field)),
  })) };
  const { user, saved } = await openEditor({
    definition,
    check: ({ sections }) => {
      const pressure = sections.flatMap(({ fields: all }) => all).find(({ id }) => id === PRESSURE);
      const isMisplaced = pressure?.isCritical != null && pressure.type === 'number' && !pressure.expected;
      return isMisplaced ? [{ kind: 'MisplacedMark', fieldId: PRESSURE, sectionId: null }] : [];
    },
  });
  await openField(user, /^Pressure/);
  await user.click(screen.getByRole('checkbox', { name: /^Mark values outside an expected range/ }));
  await save(user);
  expect((await screen.findAllByText('This kind of field cannot have this setting.')).length).toBeGreaterThan(0);
  const critical = screen.getByRole('checkbox', { name: /^Critical/ });
  expect(critical).toBeChecked();
  await user.click(critical);
  expect(critical).not.toBeInTheDocument();
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(2));
  expect(saved()[1]?.definition.sections[0]?.fields[2]).toMatchObject({ isCritical: null });
});

test('a section keeps the number and the code of the printed form', async () => {
  const { user, saved } = await openEditor();
  await write(user, /^Number of the section/, '3.1');
  await write(user, /^Code of the section/, 'B');
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]).toMatchObject({ id: CHECKS, number: '3.1', code: 'B', title: 'Checks' });
});

test('a condition asks only for earlier fields, and is saved', async () => {
  const { user, saved } = await openEditor();
  await openField(user, /^Pressure/);
  const shown = within(screen.getByRole('group', { name: 'Shown when' }));
  await user.click(shown.getByRole('button', { name: 'Add condition' }));
  const asked = shown.getByRole('combobox', { name: /^Earlier field/ });
  await user.click(asked);
  expect((await listOf(asked).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent)).toEqual(['Does the pump leak?', 'Where does it leak?']);
  await user.click(listOf(asked).getByRole('option', { name: 'Does the pump leak?', hidden: true }));
  await choose(user, 'Condition', 'is no', shown);
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]?.fields[2]?.visibleWhen).toEqual({ type: 'boolean', fieldId: LEAKS, value: false });
});

test('fields are sorted with the keyboard, and a screen reader hears the new place', async () => {
  const { user, saved } = await openEditor();
  const handle = fields().getByRole('button', { name: /^Reorder Does the pump leak\?/ });
  handle.focus();
  await user.keyboard(' ');
  await user.keyboard('{ArrowDown}');
  expect(await screen.findByText(/^Does the pump leak\?, position 2 of 3/)).toBeInTheDocument();
  await user.keyboard('{Escape}');
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections[0]?.fields.map(({ id }) => id).slice(0, 2)).toEqual([CAUSE, LEAKS]);
});

test('a field gets into another section', async () => {
  const { user, saved } = await openEditor();
  await openField(user, /^Pressure/);
  await choose(user, 'Section', 'Closing');
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  expect(saved()[0]?.definition.sections.map((section) => section.fields.length)).toEqual([2, 2]);
});

test('a fault stands at its field and in the list, and the list leads there', async () => {
  const { user } = await openEditor({ check: () => [{ kind: 'ConditionOnLaterField', fieldId: CAUSE }] });
  expect(screen.getByRole('heading', { name: '1 fault in the draft' })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
  await user.click(within(screen.getByRole('list', { name: 'Faults' })).getByRole('button', { name: /^Where does it leak\?/ }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Field: Where does it leak?' })).toHaveFocus());
  expect(screen.getAllByText('A condition asks for a field that comes later.')).toHaveLength(2);
  expect(screen.getByRole('list', { name: 'Fields of the section' })).toHaveTextContent('Fault');
});

test('a new fault of the check appears after saving', async () => {
  const { user } = await openEditor({
    check: ({ sections }) => sections.filter(({ title }) => title === '').map(({ id }) => ({ kind: 'NoText', sectionId: id })),
  });
  await user.click(screen.getByRole('button', { name: 'Add section' }));
  await save(user);
  const list = within(await screen.findByRole('list', { name: 'Faults' }));
  expect(list.getByRole('button', { name: /^Section without a title/ })).toBeInTheDocument();
});

test('typing while a save is running keeps its state and its error', async () => {
  const app = await openEditor();
  const { user } = app;
  const letGo = heldBack(app, () => problem(403, 'auth.forbidden'));
  await newTitle(user, 'Other checks');
  await save(user);
  await user.type(screen.getByRole('textbox', { name: /^Title of the section/ }), ' today');
  letGo();
  expect(await screen.findByText('You are not allowed to do this.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Other checks today');
});

test('leaving while a save is running warns first', async () => {
  const app = await openEditor();
  const { user, address } = app;
  const letGo = heldBack(app);
  await newTitle(user, 'Other checks');
  await save(user);
  await user.click(screen.getByRole('link', { name: 'Back to the procedure' }));
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(address()).toBe(`${PAGE}/edit`);
  letGo();
});

test('an editor with unsaved text stays open when the procedure is archived elsewhere', async () => {
  const { user, library } = await openEditor();
  await newTitle(user, 'Other checks');
  library.state.item = { ...library.state.item, isActive: false };
  window.dispatchEvent(new Event('visibilitychange'));
  expect(await screen.findByText('This procedure is archived. Bring it back first.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Other checks');
  expect(screen.getByRole('button', { name: 'Save' })).toHaveAttribute('aria-disabled', 'true');
  expect(screen.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
});

const theirs = { ...FORM, sections: FORM.sections.map((section) => (section.id === CHECKS ? { ...section, title: 'Their checks' } : section)) };

async function conflict() {
  const app = await openEditor();
  const { user, library } = app;
  await openField(user, /^Pressure/);
  await write(user, /^Question or label/, 'Pressure at the outlet');
  library.saveElsewhere(theirs);
  await save(user);
  const dialog = within(await screen.findByRole('dialog', { name: 'Somebody else has saved this draft' }));
  return { ...app, dialog };
}

test('the form of the last control is chosen, saved and taken away again', async () => {
  const { user, saved } = await openEditor();
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Form of the last control/ }), 'PMP-1 Pump round');
  await save(user);
  await waitFor(() => expect(saved().at(-1)?.definition.lastControlProcedureId).toBe(PUMP_ROUND.id));
  await user.click(screen.getByRole('button', { name: 'Clear selection' }));
  await save(user);
  await waitFor(() => expect(saved().at(-1)?.definition.lastControlProcedureId).toBeNull());
});

test('a chosen last control shows its name, and its fault says what to do', async () => {
  const definition = { ...FORM, lastControlProcedureId: OLD_ROUND.id };
  const library = procedureServer({ definition, check: () => [{ kind: 'UnknownLastControl', fieldId: null }] });
  await openApp(`${PAGE}/edit`, new FakeApi({ 'GET /me': WRITER, ...library.routes, [`GET ${PROCEDURES}/${OLD_ROUND.id}`]: OLD_ROUND }));
  expect(await screen.findByRole('button', { name: /OLD-1 Old round/ })).toBeInTheDocument();
  const faults = within(screen.getByRole('list', { name: 'Faults' }));
  expect(faults.getByText('Last control of the work')).toBeInTheDocument();
  expect(faults.getByText('The procedure of the last control is not published or not in use. Choose another one.')).toBeInTheDocument();
});

test('a conflict about the last control names it', async () => {
  const { user, library } = await openEditor();
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Form of the last control/ }), 'PMP-1 Pump round');
  library.saveElsewhere({ ...FORM, lastControlProcedureId: OLD_ROUND.id });
  await save(user);
  const dialog = within(await screen.findByRole('dialog', { name: CONFLICT }));
  const list = within(dialog.getByRole('list', { name: 'Differences' }));
  expect(list.getByText('Last control of the work')).toBeInTheDocument();
  expect(list.getByText('Different in both drafts')).toBeInTheDocument();
});

test('a conflict shows the difference first, and nothing typed is lost', async () => {
  const { user, dialog, library } = await conflict();
  const list = within(dialog.getByRole('list', { name: 'Differences' }));
  expect(list.getByText('Different in both drafts: Title of the section')).toBeInTheDocument();
  expect(list.getByText('Pressure at the outlet')).toBeInTheDocument();
  expect(library.state.definition).toEqual(theirs);
  await user.click(dialog.getByRole('button', { name: 'Go on editing' }));
  expect(screen.getByRole('textbox', { name: /^Question or label/ })).toHaveValue('Pressure at the outlet');
  expect(library.state.definition).toEqual(theirs);
});

test('after a conflict the own draft overwrites the saved one only on request, with its new version', async () => {
  const { user, dialog, saved } = await conflict();
  await user.click(dialog.getByRole('button', { name: 'Overwrite with my draft' }));
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(saved().map(({ version }) => version)).toEqual([7, 8]);
  expect(saved()[1]?.definition.sections[0]).toMatchObject({ title: 'Checks' });
});

test('after a conflict the saved draft can be taken instead', async () => {
  const { user, dialog, saved } = await conflict();
  await user.click(dialog.getByRole('button', { name: 'Take the saved draft' }));
  expect(await screen.findByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Their checks');
  expect(fields().getByRole('button', { name: /^Pressure/ })).toBeInTheDocument();
  expect(saved()).toHaveLength(1);
  expect(screen.getByRole('button', { name: 'Save' })).toHaveAttribute('aria-disabled', 'true');
});

test('the editor starts from a fresh draft, not from one that was read before', async () => {
  const library = procedureServer();
  const { router } = await openApp(PAGE, new FakeApi({ 'GET /me': WRITER, ...library.routes }));
  await screen.findByRole('link', { name: 'Edit draft' });
  library.saveElsewhere(theirs);
  await router.navigate(`${PAGE}/edit`);
  expect(await screen.findByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Their checks');
});

test('after a conflict at publishing the new draft is shown, and can be published', async () => {
  const { user, address, library, server } = await openEditor();
  const publish = async () => {
    await user.click(screen.getByRole('button', { name: 'Publish' }));
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  };
  library.saveElsewhere(theirs);
  await publish();
  expect(await screen.findByText('Somebody else has changed the draft. This is the new one. Check it before you publish it.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Their checks');
  await publish();
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(server.sent(`POST ${PROCEDURES}/${PUMP_ROUND.id}/publish`)).toEqual([{ version: 7 }, { version: 8 }]);
});

test('a change of the title alone is no conflict', async () => {
  const { user, library, saved } = await openEditor();
  library.saveElsewhere(library.state.definition);
  await newTitle(user, 'Other checks');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(screen.queryByRole('dialog', { name: CONFLICT })).not.toBeInTheDocument();
  expect(saved().map(({ version }) => version)).toEqual([7, 8]);
});

test('a draft that comes back different from a save is shown as a conflict', async () => {
  const { user, library, server } = await openEditor();
  server.on({ [DRAFT]: () => {
    library.saveElsewhere(theirs);
    return { definition: theirs, faults: [], version: 8 };
  } });
  await newTitle(user, 'Other checks');
  await save(user);
  expect(await screen.findByRole('dialog', { name: CONFLICT })).toBeInTheDocument();
  expect(library.state.definition).toEqual(theirs);
});

test('a save needs no second answer, and the next one uses its version', async () => {
  const { user, server, saved } = await openEditor();
  server.on({ [READ]: () => problem(403, 'auth.forbidden') });
  await newTitle(user, 'Other checks');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  await newTitle(user, 'New checks');
  await save(user);
  await waitFor(() => expect(saved().map(({ version }) => version)).toEqual([7, 8]));
});

test('an own save whose answer was lost is no conflict', async () => {
  const { user, library, server, saved } = await openEditor();
  const put = library.routes[DRAFT] as Handler;
  server.on({ [DRAFT]: async (body, path) => {
    await put(body, path);
    server.on({ [DRAFT]: put });
    return problem(403, 'auth.forbidden');
  } });
  await newTitle(user, 'Other checks');
  await save(user);
  await screen.findByText('You are not allowed to do this.');
  await newTitle(user, 'New checks');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(saved().map(({ version }) => version)).toEqual([7, 7, 8]);
  expect(library.state.definition.sections[0]?.title).toBe('New checks');
});

test('typing does not write the saved draft out again at each key', async () => {
  const { user } = await openEditor();
  const input = screen.getByRole('textbox', { name: /^Title of the section/ });
  const stringify = vi.spyOn(JSON, 'stringify');
  await user.type(input, 'abc');
  const drafts = stringify.mock.calls.map(([value]) => value as unknown).filter((value) => value instanceof Object && 'sections' in value);
  stringify.mockRestore();
  expect(drafts.length).toBeGreaterThan(0);
  expect(new Set(drafts).size).toBe(drafts.length);
});

test('leaving with unsaved changes warns first', async () => {
  const { user, address } = await openEditor();
  await write(user, /^Title of the section/, 'Other checks');
  await user.click(screen.getByRole('link', { name: 'Back to the procedure' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Leave without saving?' }));
  expect(address()).toBe(`${PAGE}/edit`);
  await user.click(question.getByRole('button', { name: 'Leave' }));
  await waitFor(() => expect(address()).toBe(PAGE));
});

test('an unsaved draft is not published, and a saved one leads to its new version', async () => {
  const { user, address, server } = await openEditor();
  const publish = screen.getByRole('button', { name: 'Publish' });
  await write(user, /^Title of the section/, 'Other checks');
  expect(publish).toHaveAttribute('aria-disabled', 'true');
  await save(user);
  await waitFor(() => expect(publish).not.toHaveAttribute('aria-disabled'));
  await user.click(publish);
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(server.sent(`POST ${PROCEDURES}/${PUMP_ROUND.id}/publish`)).toEqual([{ version: 8 }]);
});

test('the editor stays closed for a person without the right and for an archived procedure', async () => {
  const reader = account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }] });
  const refused = new FakeApi({ 'GET /me': reader, ...procedureServer().routes });
  const first = await openApp(`${PAGE}/edit`, refused);
  expect(await screen.findByText('You are not allowed to do this.')).toBeInTheDocument();
  expect(refused.asked(`GET ${PROCEDURES}/${PUMP_ROUND.id}/draft`)).toEqual([]);
  first.unmount();
  await openApp(`/procedures/${OLD_ROUND.id}/edit`, new FakeApi({ 'GET /me': WRITER, ...procedureServer({ item: OLD_ROUND }).routes }));
  expect(await screen.findByText('This procedure is archived. Bring it back first.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
});

const keptParts = () => Object.keys(window.sessionStorage).filter((key) => key.startsWith('proteofm.work:'));
const QUESTION = 'You have changes that were not saved';

/** Types a title, loses the session at the save, and opens the page again. */
async function afterLostSession({ next = WRITER, change = () => {} }: { next?: typeof WRITER; change?: (library: ReturnType<typeof procedureServer>) => void } = {}) {
  const { user, address, library, server, unmount } = await openEditor();
  server.on({ [DRAFT]: () => problem(401, 'auth.required') });
  await newTitle(user, 'Other checks');
  await save(user);
  await waitFor(() => expect(address()).toMatch(/^\/sign-in/));
  unmount();
  change(library);
  const again = new FakeApi({ 'GET /me': next, ...library.routes });
  const app = await openApp(`${PAGE}/edit`, again);
  return { ...app, library, saved: () => again.sent(DRAFT) as Change[] };
}

test('unsaved changes survive the end of the session, and are gone after the save', async () => {
  const { user, library } = await afterLostSession();
  expect(await screen.findByText(QUESTION)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Restore the changes' }));
  expect(screen.getByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Other checks');
  await save(user);
  expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
  expect(library.state.definition.sections[0]).toMatchObject({ title: 'Other checks' });
  expect(keptParts()).toEqual([]);
});

test('restored changes do not overwrite what somebody else has saved since then', async () => {
  const { user, library } = await afterLostSession({ change: ({ saveElsewhere }) => { saveElsewhere(theirs); } });
  await user.click(await screen.findByRole('button', { name: 'Restore the changes' }));
  await save(user);
  expect(await screen.findByRole('dialog', { name: CONFLICT })).toBeInTheDocument();
  expect(library.state.definition).toEqual(theirs);
});

test('kept changes can be discarded', async () => {
  const { user } = await afterLostSession();
  await user.click(await screen.findByRole('button', { name: 'Discard the changes' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Discard the changes' }));
  expect(keptParts()).not.toEqual([]);
  await user.click(question.getByRole('button', { name: 'Discard the changes' }));
  expect(await screen.findByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Checks');
  expect(keptParts()).toEqual([]);
});

test('kept changes are never shown to another person', async () => {
  await afterLostSession({ next: account({ permissions: WHOLE_ORGANIZATION, user: { ...WRITER.user, id: '0199b3a0-0000-7000-8000-0000000000a2' } }) });
  expect(await screen.findByRole('textbox', { name: /^Title of the section/ })).toHaveValue('Checks');
  expect(screen.queryByText(QUESTION)).not.toBeInTheDocument();
});

test('leaving without saving and signing out keep nothing', async () => {
  const first = await openEditor();
  await newTitle(first.user, 'Other checks');
  expect(keptParts()).toHaveLength(1);
  await first.user.click(screen.getByRole('link', { name: 'Back to the procedure' }));
  await first.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Leave' }));
  await waitFor(() => expect(first.address()).toBe(PAGE));
  expect(keptParts()).toEqual([]);
  first.unmount();

  const second = await openEditor();
  second.server.on({ 'POST /auth/sign-out': () => undefined });
  await newTitle(second.user, 'Other checks');
  expect(keptParts()).toHaveLength(1);
  await second.user.click(screen.getAllByRole('button', { name: 'Sign out' })[0] as HTMLElement);
  await waitFor(() => expect(keptParts()).toEqual([]));
});

const question = async (name: string) => within(await screen.findByRole('alertdialog', { name }));

test('a section with fields is removed only after a question', async () => {
  const { user } = await openEditor();
  await user.click(screen.getByRole('button', { name: /^Closing/ }));
  await user.click(screen.getByRole('button', { name: 'Remove section' }));
  const dialog = await question('Remove “Closing”?');
  expect(dialog.getByText('Its 1 field is removed with it.')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Cancel' }));
  expect(screen.getByRole('button', { name: /^Closing/ })).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Remove section' }));
  await user.click((await question('Remove “Closing”?')).getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: /^Closing/ })).not.toBeInTheDocument());
});

test('a field that a condition asks for is removed only after a question', async () => {
  const { user } = await openEditor();
  await openField(user, /^Does the pump leak/);
  await user.click(screen.getByRole('button', { name: 'Remove field' }));
  const dialog = await question('Remove “Does the pump leak?”?');
  expect(dialog.getByText(/^A condition of these fields asks for it: Where does it leak\?\./)).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(fields().queryByRole('button', { name: /^Does the pump leak/ })).not.toBeInTheDocument());
  await openField(user, /^Pressure/);
  await user.click(screen.getByRole('button', { name: 'Remove field' }));
  expect(fields().queryByRole('button', { name: /^Pressure/ })).not.toBeInTheDocument();
});

test('after a removal the focus goes to the entry before it, or to the button that adds one', async () => {
  const { user } = await openEditor();
  await openField(user, /^Pressure/);
  await user.click(screen.getByRole('button', { name: 'Remove field' }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Field: Where does it leak?' })).toHaveFocus());
  await openField(user, /^Does the pump leak/);
  await user.click(screen.getByRole('button', { name: 'Remove field' }));
  await user.click((await question('Remove “Does the pump leak?”?')).getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Add field' })).toHaveFocus());
  await user.click(screen.getByRole('button', { name: /^Closing/ }));
  await user.click(screen.getByRole('button', { name: 'Remove section' }));
  await user.click((await question('Remove “Closing”?')).getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Section: Checks' })).toHaveFocus());
  await user.click(screen.getByRole('button', { name: 'Remove section' }));
  await user.click((await question('Remove “Checks”?')).getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Add section' })).toHaveFocus());
});

test('after an option is removed the focus stays among the options', async () => {
  const { user } = await openEditor();
  await choose(user, 'Kind of the new field', 'One option');
  await user.click(screen.getByRole('button', { name: 'Add field' }));
  await write(user, /^Option 1/, 'Good');
  await write(user, /^Option 2/, 'Bad');
  await user.click(screen.getByRole('button', { name: 'Remove option Bad' }));
  expect(screen.getByRole('textbox', { name: /^Option 1/ })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Remove option Good' }));
  expect(screen.getByRole('button', { name: 'Add option' })).toHaveFocus();
});

test('each condition and each group has a name, and removing one leaves the others alone', async () => {
  const { user } = await openEditor();
  await openField(user, /^Pressure/);
  const shown = within(screen.getByRole('group', { name: 'Shown when' }));
  const add = shown.getByRole('button', { name: 'Add condition' });
  await user.click(add);
  await user.click(add);
  await user.click(shown.getByRole('button', { name: 'Add group' }));
  const group = within(shown.getByRole('group', { name: 'Group 3' }));
  expect(group.getByRole('group', { name: 'Condition 1' })).toBeInTheDocument();
  expect(group.getByRole('group', { name: 'Condition 2' })).toBeInTheDocument();

  const second = shown.getAllByRole('group', { name: 'Condition 2' })[0] as HTMLElement;
  await user.click(within(shown.getAllByRole('group', { name: 'Condition 1' })[0] as HTMLElement).getByRole('button', { name: 'Remove condition' }));
  // The same element goes on as the first condition. With the place as its key it would have been the one that went.
  expect(shown.getAllByRole('group', { name: 'Condition 1' })[0]).toBe(second);
  expect(add).toHaveFocus();

  await user.click(within(shown.getByRole('group', { name: 'Group 2' })).getAllByRole('button', { name: 'Remove condition' })[1] as HTMLElement);
  expect(within(shown.getByRole('group', { name: 'Group 2' })).getByRole('group', { name: 'Condition 1' })).toHaveFocus();
});

test('after the last condition the focus stays at the part, although nothing can be added there', async () => {
  const [checks, closing] = FORM.sections as [typeof FORM.sections[number], typeof FORM.sections[number]];
  const [leaks, cause, pressure] = checks.fields as [Field, Field, Field];
  const { user } = await openEditor({ definition: { sections: [{ ...checks, fields: [cause, leaks, pressure] }, closing] } });
  await openField(user, /^Where does it leak/);
  const shown = screen.getByRole('group', { name: 'Shown when' });
  expect(within(shown).queryByRole('button', { name: 'Add condition' })).not.toBeInTheDocument();
  await user.click(within(shown).getByRole('button', { name: 'Remove condition' }));
  expect(shown).toHaveFocus();
});

test('when the part of a condition goes away with its last one, the focus goes to the field', async () => {
  const [checks, closing] = FORM.sections as [typeof FORM.sections[number], typeof FORM.sections[number]];
  const [leaks, cause, pressure] = checks.fields as [Field, Field, Field];
  const both: Field = { ...pressure, isRequired: true, requiredWhen: { type: 'answered', fieldId: LEAKS } };
  const { user } = await openEditor({ definition: { sections: [{ ...checks, fields: [leaks, cause, both] }, closing] } });
  await openField(user, /^Pressure/);
  await user.click(within(screen.getByRole('group', { name: 'Required when' })).getByRole('button', { name: 'Remove condition' }));
  expect(screen.queryByRole('group', { name: 'Required when' })).not.toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'Field: Pressure' })).toHaveFocus();
});

test('the page says when the browser cannot keep the changes, until it can or the draft is saved', async () => {
  const { user } = await openEditor();
  const full = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new DOMException('full', 'QuotaExceededError'); });
  const log = vi.spyOn(console, 'error').mockImplementation(() => {});
  const warning = 'These changes are not kept in this browser tab';
  try {
    await newTitle(user, 'Other checks');
    expect(await screen.findByText(warning)).toBeInTheDocument();
    await save(user);
    expect(await screen.findByText('The draft is saved.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText(warning)).not.toBeInTheDocument());
    await newTitle(user, 'More checks');
    expect(await screen.findByText(warning)).toBeInTheDocument();
  } finally {
    full.mockRestore();
    log.mockRestore();
  }
  await newTitle(user, 'Kept checks');
  await waitFor(() => expect(screen.queryByText(warning)).not.toBeInTheDocument());
});

test('a fault of a field that is gone says so', async () => {
  const { user } = await openEditor({ check: () => [{ kind: 'NoText', fieldId: PRESSURE }, { kind: 'NoText', sectionId: CLOSING }] });
  const faults = within(screen.getByRole('list', { name: 'Faults' }));
  expect(faults.getByText('Pressure')).toBeInTheDocument();
  await openField(user, /^Pressure/);
  await user.click(screen.getByRole('button', { name: 'Remove field' }));
  expect(await faults.findByText('Removed field')).toBeInTheDocument();
  await user.click(within(screen.getByRole('list', { name: 'Sections' })).getByRole('button', { name: /^Closing/ }));
  await user.click(screen.getByRole('button', { name: 'Remove section' }));
  await user.click((await question('Remove “Closing”?')).getByRole('button', { name: 'Remove' }));
  expect(await faults.findByText('Removed section')).toBeInTheDocument();
  expect(faults.queryByText('Whole form')).not.toBeInTheDocument();
});

test('an input takes no more text than the server', async () => {
  const { user, saved } = await openEditor();
  const paste = async (name: RegExp, length: number) => {
    const input = screen.getByRole('textbox', { name });
    await user.clear(input);
    await user.click(input);
    await user.paste('a'.repeat(length));
  };
  await paste(/^Title of the section/, 301);
  await paste(/^Code of the section/, 51);
  await openField(user, /^Pressure/);
  await paste(/^Question or label/, 301);
  await paste(/^Instructions/, 4001);
  await paste(/^Unit/, 21);
  await save(user);
  await waitFor(() => expect(saved()).toHaveLength(1));
  const section = saved()[0]?.definition.sections[0];
  const field = section?.fields[2];
  expect([section?.title, section?.code, field?.label, field?.instructions, field?.type === 'number' ? field.unit : ''].map((text) => text?.length))
    .toEqual([300, 50, 300, 4000, 20]);
});
