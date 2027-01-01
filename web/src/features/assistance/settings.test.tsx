// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSISTANCE, ASSISTANCE_OFF, ASSISTANCE_ON } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator } from '../../../test/people';

const PATH = '/settings/assistance';
const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': administrator(), [`GET ${ASSISTANCE}`]: () => ASSISTANCE_ON, ...more,
});
const save = () => screen.getByRole('button', { name: 'Save' });

test('a new organization reads that every kind of help is off and what could leave the installation', async () => {
  await openApp(PATH, server({ [`GET ${ASSISTANCE}`]: () => ASSISTANCE_OFF }));

  expect(await screen.findByText(/^No recording leaves this installation\. This is the state at the start/)).toBeInTheDocument();
  expect(screen.getByText(/^No text and no picture leaves this installation for drafts of work\. This is the state at the start/)).toBeInTheDocument();
  expect(screen.getAllByText('Off')).toHaveLength(4);
  expect(screen.getByText('No steps are suggested, and no manual leaves this installation. Manuals can still be kept and opened.')).toBeInTheDocument();
  expect(screen.getByRole('checkbox', { name: 'Suggest steps from manuals' })).not.toBeChecked();
  expect(screen.getByRole('checkbox', { name: 'Write down recordings' })).not.toBeChecked();
  expect(screen.getByRole('checkbox', { name: 'Draft suggestions of work' })).not.toBeChecked();
  expect(screen.getByText(/^No measurement, report or inspection is explained by a machine\. This is the state at the start/)).toBeInTheDocument();
  expect(screen.getByRole('checkbox', { name: 'Offer possible explanations' })).not.toBeChecked();
  expect(screen.getByText(/^For explanations: the numbers and facts of the chosen measurement, report or inspection/)).toBeInTheDocument();
  expect(screen.getByRole('checkbox', { name: 'Send sensitive content as well' })).not.toBeChecked();
  expect(screen.getByText(/^Recordings and sources in a sensitive category, or without a category, then leave/)).toBeInTheDocument();
});

test('one kind is turned on without the other', async () => {
  let stored = ASSISTANCE_OFF;
  const api = server({
    [`GET ${ASSISTANCE}`]: () => stored,
    [`PUT ${ASSISTANCE}`]: () => {
      stored = { ...ASSISTANCE_OFF, transcription: ASSISTANCE_ON.transcription, version: 1 };
      return stored;
    },
  });
  const { user } = await openApp(PATH, api);

  await user.click(await screen.findByRole('checkbox', { name: 'Write down recordings' }));
  await user.type(screen.getByLabelText(/^Address of the server for recordings/), 'https://speech.north.test');
  await user.type(screen.getByLabelText(/^Access key for recordings/), 'synthetic-key');
  await user.click(save());

  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toEqual([{
    version: 0, explains: false, suggestsSteps: false, sendsSensitive: false,
    transcription: { isOn: true, address: 'https://speech.north.test', key: 'synthetic-key' },
    drafting: { isOn: false, address: null, key: null },
  }]);
  expect(await screen.findByText('Recordings go to the server below.')).toBeInTheDocument();
  expect(screen.getByText(/^No text and no picture leaves this installation/)).toBeInTheDocument();
  expect(screen.getByLabelText(/^Access key for recordings/)).toHaveValue('');
});

test('no kind is turned on without an address', async () => {
  const api = server({ [`GET ${ASSISTANCE}`]: () => ASSISTANCE_OFF });
  const { user } = await openApp(PATH, api);

  await user.click(await screen.findByRole('checkbox', { name: 'Draft suggestions of work' }));
  await user.click(save());

  expect(screen.getByLabelText(/^Address of the server for drafts/)).toBeInvalid();
  expect(screen.getByLabelText(/^Address of the server for recordings/)).toBeValid();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toEqual([]);
});

test('explanations are turned on alone, and the page then says no longer that no text leaves', async () => {
  let stored = ASSISTANCE_OFF;
  const drafting = { isOn: false, address: 'https://drafts.north.test', hasKey: false };
  const api = server({
    [`GET ${ASSISTANCE}`]: () => stored,
    [`PUT ${ASSISTANCE}`]: () => {
      stored = { ...ASSISTANCE_OFF, drafting, explains: true, version: 1 };
      return stored;
    },
  });
  const { user } = await openApp(PATH, api);

  await user.click(await screen.findByRole('checkbox', { name: 'Offer possible explanations' }));
  await user.click(save());
  const address = screen.getByLabelText(/^Address of the server for drafts/);
  expect(address).toBeInvalid();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toEqual([]);
  await user.type(address, drafting.address);
  await user.click(save());

  expect(await screen.findByText('Facts go to the server for drafts when somebody asks for an explanation.')).toBeInTheDocument();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toMatchObject([{ explains: true, drafting: { isOn: false, address: drafting.address } }]);
  expect(screen.getByText('No source of a suggestion leaves this installation. The server below only gets facts to explain.')).toBeInTheDocument();
  expect(screen.queryByText(/^No text and no picture leaves/)).toBeNull();
});

test('steps from manuals have a switch of their own and need only the server for drafts', async () => {
  let stored = ASSISTANCE_OFF;
  const api = server({
    [`GET ${ASSISTANCE}`]: () => stored,
    [`PUT ${ASSISTANCE}`]: () => {
      stored = { ...ASSISTANCE_OFF, drafting: { ...ASSISTANCE_ON.drafting, isOn: false }, suggestsSteps: true, version: 1 };
      return stored;
    },
  });
  const { user } = await openApp(PATH, api);

  await user.click(await screen.findByRole('checkbox', { name: 'Suggest steps from manuals' }));
  await user.click(save());
  expect(screen.getByLabelText(/^Address of the server for drafts/)).toBeInvalid();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toEqual([]);

  await user.type(screen.getByLabelText(/^Address of the server for drafts/), 'https://drafts.north.test');
  await user.click(save());
  expect(await screen.findByText('A person can ask for steps. The manual then goes to the server for drafts.')).toBeInTheDocument();
  expect(api.sent(`PUT ${ASSISTANCE}`)).toEqual([{
    version: 0, explains: false, suggestsSteps: true, sendsSensitive: false,
    transcription: { isOn: false, address: null, key: null },
    drafting: { isOn: false, address: 'https://drafts.north.test', key: null },
  }]);
  // The server for drafts gets manuals now, and still no work.
  expect(screen.getByText(/^No text and no picture leaves this installation/)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'All manuals' })).toHaveAttribute('href', '/manuals');
});

test('a stored key is never shown, and is kept or removed on purpose', async () => {
  const api = server({ [`PUT ${ASSISTANCE}`]: () => ASSISTANCE_ON });
  const { user } = await openApp(PATH, api);

  expect(await screen.findByLabelText(/^Access key for recordings/)).toHaveValue('');
  expect(screen.getAllByText(/^A key is stored\./)).toHaveLength(1);
  expect(screen.queryByRole('checkbox', { name: 'Remove the stored key for drafts' })).toBeNull();
  await user.click(screen.getByRole('checkbox', { name: 'Send sensitive content as well' }));
  await user.click(save());
  await waitFor(() => expect(api.sent(`PUT ${ASSISTANCE}`)).toHaveLength(1));
  await user.click(screen.getByRole('checkbox', { name: 'Remove the stored key for recordings' }));
  expect(screen.queryByLabelText(/^Access key for recordings/)).toBeNull();
  await user.click(save());

  await waitFor(() => expect(api.sent(`PUT ${ASSISTANCE}`)).toMatchObject([
    { sendsSensitive: true, transcription: { key: null }, drafting: { key: null } }, { transcription: { key: '' }, drafting: { key: null } },
  ]));
});

test('an address that the operator has not approved is refused beside its own field', async () => {
  const api = server({
    [`PUT ${ASSISTANCE}`]: () => problem(400, 'validation.failed', { errors: { 'drafting.address': ['destination_not_approved'] } }),
  });
  const { user } = await openApp(PATH, api);
  const address = await screen.findByLabelText(/^Address of the server for drafts/);
  await user.clear(address);
  await user.type(address, 'https://other.north.test');
  await user.click(save());

  await waitFor(() => expect(address).toHaveFocus());
  expect(address).toBeInvalid();
  expect(address).toHaveValue('https://other.north.test');
  expect(screen.getByLabelText(/^Address of the server for recordings/)).toBeValid();
});

test('the settings of somebody else are read again after a conflict', async () => {
  let stored = ASSISTANCE_ON;
  const api = server({
    [`GET ${ASSISTANCE}`]: () => stored,
    [`PUT ${ASSISTANCE}`]: () => {
      stored = { ...ASSISTANCE_OFF, version: 4 };
      return problem(409, 'version.conflict');
    },
  });
  const { user } = await openApp(PATH, api);
  await user.click(await screen.findByRole('checkbox', { name: 'Send sensitive content as well' }));
  await user.click(save());
  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Load the current version?' }));
  await user.click(question.getByRole('button', { name: 'Replace and load' }));

  expect(await screen.findByText(/^No recording leaves this installation/)).toBeInTheDocument();
});

test('a person without the right cannot open the settings', async () => {
  await openApp(PATH, server({ [`GET ${ASSISTANCE}`]: () => problem(403, 'auth.forbidden') }));

  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('button', { name: 'Save' })).toBeNull();
});
