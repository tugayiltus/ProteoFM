// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { DOCUMENTS, FINDINGS, LEAKING as FOUND, RECORDS } from '../../../test/findings';
import { answered, DRY, evidence, FAILED, INSPECTIONS, inspectionServer, LEAKING, OPEN, signature, SIGNED } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CAUSE, LEAKS, PRESSURE } from '../../../test/procedures';

const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: null },
] });
const PAGE = `/inspections/${OPEN.id}`;
const ONE = `${INSPECTIONS}/${OPEN.id}`;
const SUBMIT = `POST ${ONE}/submit`;
const CANCEL = `POST ${ONE}/cancel`;
const COMPLETE = { answers: [answered(DRY)], pieces: [evidence(0, { fieldId: SIGNED, signature: signature(true) })] };

const apiOf = (routes: Record<string, Handler | Reply>, me = TECHNICIAN) => new FakeApi({ 'GET /me': me, ...routes });
const question = async (name: string) => within(await screen.findByRole('group', { name }));

test('what is missing stands in a list, and each entry leads to its question', async () => {
  const api = apiOf(inspectionServer().routes);
  const { user } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Hand in the inspection' });
  expect(screen.getByText('2 questions still need something:')).toBeInTheDocument();
  // Nobody is told off before trying to hand it in.
  expect((await question('1.1 Does the pump leak?')).queryByText('An answer is required.')).not.toBeInTheDocument();
  await user.click(button);
  expect(await screen.findByText('Complete these questions first.')).toBeInTheDocument();
  expect((await question('1.1 Does the pump leak?')).getByText('An answer is required.')).toBeInTheDocument();
  expect(api.sent(SUBMIT)).toEqual([]);
  await user.click(screen.getByRole('button', { name: /Signature of the technician/ }));
  const signing = await question('Signature of the technician');
  await waitFor(() => expect(signing.getByRole('button', { name: 'Draw' })).toHaveFocus());
});

test('a complete inspection is handed in after a question, and is then only for reading', async () => {
  const api = apiOf(inspectionServer(COMPLETE).routes);
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Hand in the inspection' }));
  const dialog = within(await screen.findByRole('alertdialog'));
  expect(api.sent(SUBMIT)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Hand in the inspection' }));
  expect(await screen.findByText('Handed in')).toBeInTheDocument();
  expect(api.sent(SUBMIT)).toEqual([{ version: 1 }]);
  await waitFor(() => expect(screen.queryByRole('radio')).not.toBeInTheDocument());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Pump round' })).toHaveFocus());
});

test.each([
  ['inspection.evidence_not_clean', /^The check of the marked files is not finished/],
  ['inspection.incomplete', /^Something is still missing/],
  ['version.conflict', 'Someone else has changed this in the meantime.'],
])('the refusal %s is said in words, and the inspection stays open', async (code, words) => {
  const api = apiOf({ ...inspectionServer(COMPLETE).routes, [SUBMIT]: () => problem(409, code) });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Hand in the inspection' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Hand in the inspection' }));
  expect(await screen.findByText(words)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Hand in the inspection' })).toBeInTheDocument();
});

test('a finished inspection shows its result, its times and what failed', async () => {
  const { routes } = inspectionServer({ item: FAILED, answers: [answered(LEAKING), answered({ type: 'text', fieldId: CAUSE, value: 'At the seal' })], more: {
    handedInByName: 'Can Demir',
    result: { score: 66.67, points: 20, highestPoints: 30, failedFieldIds: [LEAKS, PRESSURE], criticalFieldIds: [LEAKS], isNonconforming: true },
  } });
  const { user } = await openApp(`/inspections/${FAILED.id}`, apiOf(routes));
  expect(await screen.findByText('20 of 30')).toBeInTheDocument();
  expect(screen.getAllByText('Critical failures').length).toBeGreaterThan(0);
  expect(screen.getByText('At the seal')).toBeInTheDocument();
  expect(screen.getByText('Finished')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Hand in the inspection' })).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Pressure' }));
  await waitFor(() => expect(screen.getByRole('group', { name: 'Pressure' })).toHaveFocus());
});

test('a finished inspection shows its findings and its records, an open one asks for neither', async () => {
  const more = {
    [`GET ${FINDINGS}`]: () => ({ items: [FOUND.item], total: 1 }),
    [`GET ${DOCUMENTS}`]: () => ({ items: RECORDS, total: RECORDS.length }),
  };
  const open = apiOf({ ...inspectionServer().routes, ...more });
  const { unmount } = await openApp(PAGE, open);
  await screen.findByRole('button', { name: 'Hand in the inspection' });
  expect(open.asked(`GET ${FINDINGS}`)).toEqual([]);
  expect(open.asked(`GET ${DOCUMENTS}`)).toEqual([]);
  unmount();
  const finished = apiOf({ ...inspectionServer({ item: FAILED }).routes, ...more });
  await openApp(`/inspections/${FAILED.id}`, finished);
  expect(await screen.findByRole('link', { name: FOUND.item.title })).toHaveAttribute('href', `/findings/${FOUND.id}`);
  expect(await screen.findByRole('list', { name: 'Maintenance records' })).toBeInTheDocument();
  expect(finished.asked(`GET ${FINDINGS}`)[0]).toContain(`inspectionId=${FAILED.id}`);
  expect(finished.asked(`GET ${DOCUMENTS}`)[0]).toContain(`inspectionId=${FAILED.id}`);
});

test('a planner cancels an open inspection only with a reason', async () => {
  const { routes } = inspectionServer({ more: { canAnswer: false, canCancel: true } });
  const api = apiOf(routes, PLANNER);
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Cancel the inspection' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Cancel the inspection' }));
  await user.click(dialog.getByRole('button', { name: 'Cancel the inspection' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(api.sent(CANCEL)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' Wrong pump ');
  await user.click(dialog.getByRole('button', { name: 'Cancel the inspection' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(CANCEL)).toEqual([{ version: 1, reason: 'Wrong pump' }]);
  expect(await screen.findByText('Wrong pump')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Cancel the inspection' })).not.toBeInTheDocument();
});

test('a technician whose work is not in progress reads why there is nothing to fill in', async () => {
  await openApp(PAGE, apiOf(inspectionServer({ more: { canAnswer: false } }).routes));
  expect(await screen.findByText(/^Only the technician of the work fills this in/)).toBeInTheDocument();
  expect(screen.queryByRole('radio')).not.toBeInTheDocument();
});
