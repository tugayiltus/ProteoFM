// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { answered, DRY, INSPECTIONS, inspectionServer, LATE, LEAKING, OPEN } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CAUSE, LEAKS, PRESSURE } from '../../../test/procedures';
import { typeOver } from '../../../test/queries';
import type { components } from '../../api/schema';

type Schemas = components['schemas'];

const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PAGE = `/inspections/${OPEN.id}`;
const ONE = `${INSPECTIONS}/${OPEN.id}`;
const ANSWER = `PUT ${ONE}/answers/${LEAKS}`;
const LOST = () => { throw new TypeError('Failed to fetch'); };

const apiOf = (routes: Record<string, Handler | Reply>) => new FakeApi({ 'GET /me': TECHNICIAN, ...routes });
const question = async (name: string) => within(await screen.findByRole('group', { name }));
const leaks = () => question('1.1 Does the pump leak?');

test('an answer is saved by itself with its version, and shows the question that depends on it', async () => {
  const api = apiOf(inspectionServer().routes);
  const { user } = await openApp(PAGE, api);
  await user.click((await leaks()).getByRole('radio', { name: 'Yes' }));
  expect(await (await leaks()).findByText('Saved')).toBeInTheDocument();
  expect(api.sent(ANSWER)).toEqual([{ version: 0, answer: LEAKING }]);
  await user.click((await leaks()).getByRole('radio', { name: 'No' }));
  await waitFor(() => expect(api.sent(ANSWER)[1]).toEqual({ version: 1, answer: DRY }));
  await waitFor(() => expect(screen.queryByRole('group', { name: 'Where does it leak?' })).not.toBeInTheDocument());
});

test('a typed text is sent once after a pause, and a mark says that a value is unusual', async () => {
  const api = apiOf(inspectionServer({ answers: [answered(LEAKING)] }).routes);
  const { user } = await openApp(PAGE, api);
  const cause = await question('Where does it leak?');
  await user.type(cause.getByRole('textbox', { name: /Where does it leak/ }), 'At the seal');
  expect(await cause.findByText('Saved')).toBeInTheDocument();
  expect(api.sent(`PUT ${ONE}/answers/${CAUSE}`)).toEqual([{ version: 0, answer: { type: 'text', fieldId: CAUSE, value: 'At the seal' } }]);
  const pressure = await question('Pressure');
  await user.type(pressure.getByRole('spinbutton', { name: /Pressure/ }), '9');
  await user.tab();
  expect((await pressure.findAllByText('Outside the expected range.')).length).toBeGreaterThan(0);
  expect(api.sent(`PUT ${ONE}/answers/${PRESSURE}`).at(-1)).toEqual({ version: 0, answer: { type: 'number', fieldId: PRESSURE, value: 9 } });
});

test('a text that is no day keeps the inspection open, and the day before it does not count as saved', async () => {
  const definition: Schemas['ProcedureDefinition'] = {
    sections: [{ id: 'service', title: 'Service', fields: [{ type: 'date', id: 'serviced', phase: 'Work', label: 'Last service' }] }],
  };
  const { routes } = inspectionServer({ definition, answers: [answered({ type: 'date', fieldId: 'serviced', value: '2027-01-02' })] });
  const send = `PUT ${ONE}/answers/serviced`;
  const api = apiOf(routes);
  const { user } = await openApp(PAGE, api);
  const service = await question('Last service');
  const day = service.getByLabelText<HTMLInputElement>(/^Last service/);
  const handIn = screen.getByRole('button', { name: 'Hand in the inspection' });
  expect(handIn).not.toHaveAttribute('aria-disabled', 'true');
  await typeOver(user, day, 'no day');
  await waitFor(() => expect(handIn).toHaveAttribute('aria-disabled', 'true'));
  expect(day).toBeInvalid();
  expect(service.queryByText('Saved')).not.toBeInTheDocument();
  await user.click(handIn);
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(api.sent(send)).toEqual([]);

  await typeOver(user, day, '2027-01-03');
  await waitFor(() => expect(api.sent(send)).toEqual([{ version: 1, answer: { type: 'date', fieldId: 'serviced', value: '2027-01-03' } }]));
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a text that is no number keeps the inspection open, and the number before it does not count as saved', async () => {
  const definition: Schemas['ProcedureDefinition'] = {
    sections: [{
      id: 'service', title: 'Service',
      fields: [{ type: 'number', id: 'hours', phase: 'Work', label: 'Hours of operation', unit: 'h', precision: 0, minimum: 0, maximum: 99 }],
    }],
  };
  const { routes } = inspectionServer({ definition, answers: [answered({ type: 'number', fieldId: 'hours', value: 12 })] });
  const send = `PUT ${ONE}/answers/hours`;
  const api = apiOf(routes);
  const { user } = await openApp(PAGE, api);
  const operation = await question('Hours of operation');
  const hours = operation.getByRole<HTMLInputElement>('spinbutton', { name: /^Hours of operation/ });
  const handIn = screen.getByRole('button', { name: 'Hand in the inspection' });
  expect(handIn).not.toHaveAttribute('aria-disabled', 'true');
  await typeOver(user, hours, 'many');
  await waitFor(() => expect(handIn).toHaveAttribute('aria-disabled', 'true'));
  expect(hours).toBeInvalid();
  expect(operation.queryByText('Saved')).not.toBeInTheDocument();
  await user.click(handIn);
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(api.sent(send)).toEqual([]);

  await typeOver(user, hours, '13');
  await waitFor(() => expect(api.sent(send)).toEqual([{ version: 1, answer: { type: 'number', fieldId: 'hours', value: 13 } }]));
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));
});

test('without a network the notice stays, leaving asks, and the same key goes with the next attempt', async () => {
  const { routes } = inspectionServer();
  const api = apiOf({ ...routes, [ANSWER]: LOST });
  const { user, address } = await openApp(PAGE, api);
  await user.click((await leaks()).getByRole('radio', { name: 'Yes' }));
  expect(await screen.findByText('1 answer is not saved')).toBeInTheDocument();
  const asked = await leaks();
  expect(asked.getByText('Not saved. The connection failed.')).toBeInTheDocument();
  expect(asked.queryByText('Saved')).not.toBeInTheDocument();
  expect(asked.getByRole('radio', { name: 'Yes' })).toBeChecked();
  expect(screen.getByRole('button', { name: 'Hand in the inspection' })).toHaveAttribute('aria-disabled', 'true');

  await user.click(screen.getByRole('link', { name: 'All inspections' }));
  expect(await screen.findByRole('alertdialog')).toBeInTheDocument();
  expect(address()).toBe(PAGE);
  await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' }));

  api.on({ [ANSWER]: routes[ANSWER] });
  await user.click(screen.getByRole('button', { name: 'Save all again' }));
  await waitFor(() => expect(screen.queryByText('1 answer is not saved')).not.toBeInTheDocument());
  const calls = api.calls.filter(({ route }) => route === ANSWER);
  expect(calls.map(({ body }) => body)).toEqual([{ version: 0, answer: LEAKING }, { version: 0, answer: LEAKING }]);
  expect(calls[1]?.headers.get('Idempotency-Key')).toBe(calls[0]?.headers.get('Idempotency-Key'));
});

test('when the network returns, what was not saved goes out by itself', async () => {
  const { routes } = inspectionServer();
  const api = apiOf({ ...routes, [ANSWER]: LOST });
  const { user } = await openApp(PAGE, api);
  await user.click((await leaks()).getByRole('radio', { name: 'Yes' }));
  expect(await screen.findByText('1 answer is not saved')).toBeInTheDocument();
  api.on({ [ANSWER]: routes[ANSWER] });
  window.dispatchEvent(new Event('online'));
  expect(await (await leaks()).findByText('Saved')).toBeInTheDocument();
});

test('two different answers are both shown, and the person keeps the own one', async () => {
  const { routes, answerElsewhere } = inspectionServer();
  const api = apiOf(routes);
  const { user } = await openApp(PAGE, api);
  await leaks();
  answerElsewhere(DRY);
  await user.click((await leaks()).getByRole('radio', { name: 'Yes' }));
  expect(await screen.findByText('Ada Yılmaz has saved another answer in the meantime.')).toBeInTheDocument();
  expect(screen.getByText('Saved answer: No')).toBeInTheDocument();
  expect(screen.getByText('Your answer: Yes')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Keep my answer' }));
  expect(await (await leaks()).findByText('Saved')).toBeInTheDocument();
  expect(api.sent(ANSWER).at(-1)).toEqual({ version: 1, answer: LEAKING });
});

test('the person can take the answer of somebody else', async () => {
  const { routes, answerElsewhere } = inspectionServer();
  const api = apiOf(routes);
  const { user } = await openApp(PAGE, api);
  await leaks();
  answerElsewhere(DRY);
  await user.click((await leaks()).getByRole('radio', { name: 'Yes' }));
  await user.click(await screen.findByRole('button', { name: 'Take the saved answer' }));
  await waitFor(async () => expect((await leaks()).getByRole('radio', { name: 'No' })).toBeChecked());
  expect(api.sent(ANSWER)).toHaveLength(1);
});

test('a planned inspection is only read until its technician starts it', async () => {
  const api = apiOf(inspectionServer({ item: LATE, more: { canStart: true, canAnswer: false } }).routes);
  const { user } = await openApp(`/inspections/${LATE.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Start the inspection' }));
  expect(await screen.findByRole('radio', { name: 'Yes' })).toBeInTheDocument();
  expect(api.sent(`POST ${INSPECTIONS}/${LATE.id}/start`)).toEqual([{ version: 1 }]);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Pump round' })).toHaveFocus());
});
