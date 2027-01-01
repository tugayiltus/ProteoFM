// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, chooseEntry, rowOf } from '../../../test/queries';
import { CAN } from '../../../test/workOrders';
import { ELECTRICAL, ELECTRICAL_PROOF, OLD_PROOF, onWorkforce, PEOPLE } from '../../../test/workforce';
import type { Permission } from '../../api/session';

const PLANNER: Permission[] = ['ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'];
const PROOFS = `${PEOPLE}/${CAN.id}/qualifications`;

async function openQualifications(more: Record<string, Handler | Reply> = {}) {
  const server = onWorkforce(new FakeApi({
    'GET /me': account({ permissions: PLANNER.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: [], total: 0 }),
  })).on(more);
  const { user } = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(user, CAN.name, 'Qualifications');
  const dialog = within(await screen.findByRole('dialog', { name: 'Qualifications' }));
  await dialog.findByRole('list', { name: 'Qualifications' });
  return { user, server, dialog };
}

test('a qualification stands with its days and its document, and one that ended says so', async () => {
  const { dialog } = await openQualifications();
  expect(dialog.getByText('Jan 15, 2026 to Jan 31, 2027')).toBeInTheDocument();
  expect(dialog.getByRole('link', { name: 'certificate.pdf' })).toHaveAttribute('href', expect.stringContaining(ELECTRICAL_PROOF.fileId ?? 'no file'));
  const old = within(dialog.getByText('Jan 1, 2020 to Dec 31, 2020').closest('li') ?? document.body);
  expect(old.getByText('Not valid any more')).toBeInTheDocument();
  expect(old.getByText('No document')).toBeInTheDocument();
});

test('a qualification without a last day has no end', async () => {
  const route = `POST ${PROOFS}`;
  const { user, server, dialog } = await openQualifications({ [route]: () => [ELECTRICAL_PROOF] });
  await chooseEntry(user, dialog.getByRole('button', { name: /^Skill/ }), ELECTRICAL.name);
  await user.type(dialog.getByLabelText(/^Valid from/), '2027-01-31{Enter}');
  await user.click(dialog.getByRole('button', { name: 'Add qualification' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ skillId: ELECTRICAL.id, validFrom: '2027-01-31', validUntil: null }]));
  expect(await dialog.findByText('The qualification is recorded.')).toBeInTheDocument();
});

test('a last day that cannot be read is not taken for no end', async () => {
  const route = `POST ${PROOFS}`;
  const { user, server, dialog } = await openQualifications({ [route]: () => [ELECTRICAL_PROOF] });
  await chooseEntry(user, dialog.getByRole('button', { name: /^Skill/ }), ELECTRICAL.name);
  await user.type(dialog.getByLabelText(/^Valid from/), '2027-01-31{Enter}');
  await user.type(dialog.getByLabelText(/^Valid until/), 'soon{Enter}');
  await user.click(dialog.getByRole('button', { name: 'Add qualification' }));
  await waitFor(() => expect(dialog.getByLabelText(/^Valid until/)).toBeInvalid());
  expect(server.sent(route)).toEqual([]);
});

test('a document is added to the qualification that it proves', async () => {
  const route = `POST ${PROOFS}/${OLD_PROOF.id}/document`;
  const { user, server, dialog } = await openQualifications({ [route]: () => [ELECTRICAL_PROOF, { ...OLD_PROOF, fileName: 'forklift.pdf' }] });
  await user.click(dialog.getByRole('button', { name: `Add a document for ${OLD_PROOF.skillName} from Jan 1, 2020` }));
  await user.upload(dialog.getByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('forklift.pdf', 'application/pdf'));
  await user.click(dialog.getByRole('button', { name: 'Upload' }));
  await waitFor(() => expect(server.asked(route)).toEqual(['name=forklift.pdf']));
  expect(server.sent(route)).toEqual([{ type: 'application/pdf', text: 'pixels' }]);
});

test('a qualification is removed after a question', async () => {
  const route = `DELETE ${PROOFS}/${ELECTRICAL_PROOF.id}`;
  const { user, server, dialog } = await openQualifications({ [route]: () => [OLD_PROOF] });
  const name = `Remove ${ELECTRICAL.name} from Jan 15, 2026`;
  await user.click(dialog.getByRole('button', { name }));
  expect(server.asked(route)).toEqual([]);
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await waitFor(() => expect(server.asked(route)).toHaveLength(1));
});

test('after the last qualification is removed, the focus stays inside the dialog', async () => {
  let items = [ELECTRICAL_PROOF];
  let letGo = () => {};
  // The dialog moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const { user, dialog } = await openQualifications({
    [`GET ${PROOFS}`]: () => items,
    [`DELETE ${PROOFS}/${ELECTRICAL_PROOF.id}`]: async () => {
      await gate;
      items = [];
      return items;
    },
  });
  const name = `Remove ${ELECTRICAL.name} from Jan 15, 2026`;
  await user.click(dialog.getByRole('button', { name }));
  const confirm = within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name });
  await user.click(confirm);
  await waitFor(() => expect(confirm).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await dialog.findByText('No qualification')).toBeInTheDocument();
  await waitFor(() => expect(dialog.getByRole('group', { name: 'Qualifications' })).toHaveFocus());
});
