// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, WHOLE_ORGANIZATION } from '../../../test/people';
import { CAUSE, CHECKS, FORM, LEAKS, OLD_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { listOf } from '../../../test/queries';
import type { components } from '../../api/schema';

type Change = components['schemas']['ProcedureDraftChange'];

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

test('a field of every kind can be added, but no picture', async () => {
  const { user, saved } = await openEditor();
  const kind = screen.getByRole('combobox', { name: /^Kind of the new field/ });
  await user.click(kind);
  const names = (await listOf(kind).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual([
    'Text', 'Number', 'Checkbox', 'Yes or no', 'One option', 'Several options', 'Score', 'Date', 'Photo', 'Signature', 'Sound recording', 'File', 'Place', 'Barcode',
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
  expect(screen.getByRole('button', { name: 'Publish' })).toBeDisabled();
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
  expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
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
  expect(publish).toBeDisabled();
  await save(user);
  await waitFor(() => expect(publish).toBeEnabled());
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
