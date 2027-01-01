// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { MANUAL } from '../../../test/files';
import { DOCUMENTS, FINDINGS, LEAKING as FOUND, RECORDS } from '../../../test/findings';
import { answered, DRY, evidence, FAILED, FULL_FORM, INSPECTIONS, inspectionServer, LEAKING, OPEN, signature, SIGNED, TOO_HIGH, withManual } from '../../../test/inspections';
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
  // The count stands beside the button too, because the list is out of view while somebody answers.
  expect(screen.getByText('2 questions open')).toBeInTheDocument();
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

test('a step with a manual asks for a confirmation, which says that it proves no qualification', async () => {
  const api = apiOf(inspectionServer({ ...COMPLETE, definition: withManual(FULL_FORM) }).routes);
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Hand in the inspection' }));
  const pressure = await question('Pressure');
  expect(pressure.getByText('Look at the document and the video of this step first, then confirm it.')).toBeInTheDocument();
  expect(pressure.getByText(/It does not prove a qualification\.$/)).toBeInTheDocument();
  expect(api.sent(SUBMIT)).toEqual([]);

  await user.click(pressure.getByRole('button', { name: 'I have looked at it' }));
  expect(await pressure.findByText(/^Looked at by Can Demir, /)).toBeInTheDocument();
  expect(api.sent(`PUT ${ONE}/reviews/${PRESSURE}`)).toEqual([{ documentId: MANUAL.id, videoId: null }]);
  expect(pressure.queryByRole('button', { name: 'I have looked at it' })).not.toBeInTheDocument();
  await waitFor(() => expect(pressure.getByRole('spinbutton')).toHaveFocus());
  await user.click(screen.getByRole('button', { name: 'Hand in the inspection' }));
  expect(await screen.findByRole('alertdialog')).toBeInTheDocument();
});

test('the confirmation of somebody else is shown, and does not count for this person', async () => {
  const { routes, state } = inspectionServer({ ...COMPLETE, definition: withManual(FULL_FORM) });
  state.reviews = [{ fieldId: PRESSURE, documentId: MANUAL.id, videoId: null, reviewedByName: 'Nora Berg', reviewedAt: '2027-01-04T09:10:00Z', isMine: false }];
  await openApp(PAGE, apiOf(routes));
  const pressure = await question('Pressure');
  expect(pressure.getByText(/^Looked at by Nora Berg, /)).toBeInTheDocument();
  expect(pressure.getByRole('button', { name: 'I have looked at it' })).toBeInTheDocument();
  expect(screen.getByText('1 question still needs something:')).toBeInTheDocument();
});

test('a value outside the range takes a serial number and the need for a service into the work that follows', async () => {
  let isWrong = true;
  const { routes } = inspectionServer({ ...COMPLETE, answers: [answered(DRY), answered(TOO_HIGH)] });
  const submit = routes[SUBMIT] as Handler;
  const api = apiOf({ ...routes, [SUBMIT]: (...given: Parameters<Handler>) => (isWrong ? problem(422, 'inspection.wrong_serial') : submit(...given)) });
  const { user } = await openApp(PAGE, api);
  const need = await question('What follows for “Pressure”');
  const handIn = async () => {
    await user.click(screen.getByRole('button', { name: 'Hand in the inspection' }));
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Hand in the inspection' }));
  };
  await user.type(need.getByRole('textbox', { name: /^Serial number of the piece/ }), ' SN-9 ');
  await user.click(need.getByRole('checkbox', { name: /^Needs a service/ }));
  await handIn();
  expect((await screen.findAllByText('This serial number does not belong to this work. Check the number on the part.'))[0]).toBeInTheDocument();

  // What was entered stays, so only the number has to be put right.
  isWrong = false;
  const serial = need.getByRole('textbox', { name: /^Serial number of the piece/ });
  expect(serial).toHaveValue(' SN-9 ');
  await user.clear(serial);
  await user.type(serial, 'SN-7');
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  await handIn();
  expect(await screen.findByText('Handed in')).toBeInTheDocument();
  expect(api.sent(SUBMIT)).toEqual([
    { version: 1, followUps: [{ fieldId: PRESSURE, serial: 'SN-9', needsService: true }] },
    { version: 1, followUps: [{ fieldId: PRESSURE, serial: 'SN-7', needsService: true }] },
  ]);
});

test('leaving asks when a serial number was entered and not handed in', async () => {
  const api = apiOf(inspectionServer({ ...COMPLETE, answers: [answered(DRY), answered(TOO_HIGH)] }).routes);
  const { user, address } = await openApp(PAGE, api);
  const need = await question('What follows for “Pressure”');
  await user.type(need.getByRole('textbox', { name: /^Serial number of the piece/ }), 'SN-7');
  // The entry goes with the hand-in, so it does not hold it up.
  expect(screen.getByRole('button', { name: 'Hand in the inspection' })).not.toHaveAttribute('aria-disabled', 'true');
  await user.click(screen.getByRole('link', { name: 'All inspections' }));
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(address()).toBe(PAGE);
});

test('a value outside the range needs no further entry', async () => {
  const api = apiOf(inspectionServer({ ...COMPLETE, answers: [answered(DRY), answered(TOO_HIGH)] }).routes);
  const { user } = await openApp(PAGE, api);
  await question('What follows for “Pressure”');
  await user.click(screen.getByRole('button', { name: 'Hand in the inspection' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Hand in the inspection' }));
  expect(await screen.findByText('Handed in')).toBeInTheDocument();
  expect(api.sent(SUBMIT)).toEqual([{ version: 1 }]);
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

test('an answer that came too late is thrown away only after a question', async () => {
  const { routes, state } = inspectionServer();
  const api = apiOf({ ...routes, [`PUT ${ONE}/answers/${LEAKS}`]: () => {
    state.more = { ...state.more, canAnswer: false };
    return problem(409, 'inspection.wrong_status');
  } });
  const { user } = await openApp(PAGE, api);
  await user.click((await question('1.1 Does the pump leak?')).getByRole('radio', { name: 'Yes' }));
  const notice = /^The inspection takes no answers now/;
  expect(await screen.findByText(notice)).toBeInTheDocument();
  const discard = { name: 'Discard my answer' };
  await user.click(screen.getByRole('button', discard));
  const asked = within(await screen.findByRole('alertdialog', discard));
  expect(asked.getByText('1 answer that is not saved will be lost.')).toBeInTheDocument();
  expect(screen.getByText(notice)).toBeInTheDocument();
  await user.click(asked.getByRole('button', discard));
  await waitFor(() => expect(screen.queryByText(notice)).not.toBeInTheDocument());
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
