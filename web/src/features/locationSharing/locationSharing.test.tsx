// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { afterEach, expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { carryDevice, leaveDevice, NOT_FOUND, REFUSED } from '../../../test/device';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator } from '../../../test/people';
import { DECIDED, onSharing, OWN, SHARING_SHIFT, sharingState, TERMS, UNDECIDED } from '../../../test/sharing';

const PAGE = '/profile/location-sharing';
const START = { name: 'Agree and start' };
const SIGN = 'This browser sends your position';
const BY_HAND = 'Work can still be assigned to you by hand, without a position.';

const server = (more: Record<string, Handler | Reply> = {}) => onSharing(new FakeApi({ 'GET /me': administrator() }), more);

afterEach(leaveDevice);

/** Presses a button as soon as the step before it is done. */
async function press(user: UserEvent, name: string) {
  await waitFor(() => expect(screen.getByRole('button', { name })).not.toHaveAttribute('aria-disabled', 'true'));
  await user.click(screen.getByRole('button', { name }));
}

test('the rules stand before the button, and nothing is asked before it is pressed', async () => {
  const device = carryDevice();
  await openApp(PAGE, server());

  const start = await screen.findByRole('button', START);
  const purpose = screen.getByText(TERMS.purpose);
  expect(purpose.compareDocumentPosition(start) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(screen.getByText(/only while this app is open and visible/)).toBeInTheDocument();
  expect(device.asked).toBe(0);
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
});

test('without a decision of the organization nothing can start', async () => {
  await openApp(PAGE, server({ [`GET ${OWN}`]: sharingState(null, UNDECIDED) }));

  expect(await screen.findByText('Nothing is collected.')).toBeInTheDocument();
  expect(screen.queryByRole('button', START)).not.toBeInTheDocument();
});

test('without a shift that runs now nothing can start', async () => {
  await openApp(PAGE, server({ [`GET ${OWN}`]: { ...sharingState(), shifts: [] } }));

  expect(await screen.findByText('No shift of yours runs now')).toBeInTheDocument();
  expect(screen.queryByRole('button', START)).not.toBeInTheDocument();
});

test('starting asks the browser, agrees to the rules on the page and shows the sign everywhere', async () => {
  const device = carryDevice();
  const api = server({ [`POST ${OWN}/start`]: sharingState({}) });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', START));

  expect(await screen.findByText(SIGN)).toBeInTheDocument();
  expect(screen.getByText('Your position is sent from this page')).toBeInTheDocument();
  expect(device.asked).toBe(1);
  expect(api.sent(`POST ${OWN}/start`)).toEqual([{ shiftId: SHARING_SHIFT.shiftId, policyNumber: DECIDED.number }]);
});

test('a refusal of the browser is explained and starts nothing', async () => {
  const device = carryDevice();
  device.refusal = REFUSED;
  const api = server();
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', START));

  await expectAlert('The browser refused the permission for your position');
  expect(screen.getByText(BY_HAND)).toBeInTheDocument();
  expect(api.sent(`POST ${OWN}/start`)).toEqual([]);
});

test('a browser without positions is explained and starts nothing', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', START));

  await expectAlert('This browser cannot tell a position');
  expect(api.sent(`POST ${OWN}/start`)).toEqual([]);
});

test('a device that does not find itself yet can start', async () => {
  carryDevice().refusal = NOT_FOUND;
  const { user } = await openApp(PAGE, server({ [`POST ${OWN}/start`]: sharingState({}) }));
  await user.click(await screen.findByRole('button', START));

  expect(await screen.findByText(SIGN)).toBeInTheDocument();
});

test('rules that changed while the person read them are shown again', async () => {
  carryDevice();
  let policy = DECIDED;
  const { user } = await openApp(PAGE, server({
    [`GET ${OWN}`]: () => sharingState(null, policy),
    [`POST ${OWN}/start`]: () => {
      policy = { ...DECIDED, number: 4, terms: { ...TERMS, purpose: 'Plan the rounds of the night.' } };
      return problem(409, 'sharing.policy_changed');
    },
  }));
  await user.click(await screen.findByRole('button', START));

  expect(await screen.findByText('Plan the rounds of the night.')).toBeInTheDocument();
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
});

test('a break ends the sending at once, and going on asks nobody again for the rules', async () => {
  carryDevice();
  const { user } = await openApp(PAGE, server({
    [`POST ${OWN}/start`]: sharingState({}),
    [`POST ${OWN}/pause`]: sharingState({ isPaused: true }),
    [`POST ${OWN}/resume`]: sharingState({}),
  }));
  await user.click(await screen.findByRole('button', START));
  await press(user, 'Pause');

  expect(await screen.findByText('Paused. No position is sent.')).toBeInTheDocument();
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();

  await press(user, 'Resume');
  expect(await screen.findByText(SIGN)).toBeInTheDocument();
});

test('stopping ends the session, and the sign goes', async () => {
  carryDevice();
  const api = server({ [`POST ${OWN}/start`]: sharingState({}), [`POST ${OWN}/stop`]: sharingState() });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', START));
  await press(user, 'Stop sharing');

  expect(await screen.findByRole('button', START)).toBeInTheDocument();
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
  expect(api.sent(`POST ${OWN}/stop`)).toHaveLength(1);
});

test('a stop that does not reach the server still ends the sending here', async () => {
  carryDevice();
  let state = sharingState();
  const { user } = await openApp(PAGE, server({
    [`GET ${OWN}`]: () => state,
    [`POST ${OWN}/start`]: () => {
      state = sharingState({});
      return state;
    },
    [`POST ${OWN}/stop`]: () => problem(503, 'server.unavailable'),
  }));
  await user.click(await screen.findByRole('button', START));
  await press(user, 'Stop sharing');

  expect(await screen.findByText('Sharing is on, but this page sends no position')).toBeInTheDocument();
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
});

test('after a new start of the app nothing is sent until the person says so', async () => {
  const device = carryDevice();
  const { user } = await openApp(PAGE, server({ [`GET ${OWN}`]: sharingState({}) }));

  expect(await screen.findByText('Sharing is on, but this page sends no position')).toBeInTheDocument();
  expect(device.asked).toBe(0);
  await user.click(screen.getByRole('button', { name: 'Go on sending from this page' }));
  expect(await screen.findByText(SIGN)).toBeInTheDocument();
});

test('a new decision needs a new consent', async () => {
  carryDevice();
  const api = server({
    [`GET ${OWN}`]: sharingState({ needsConsent: true }),
    [`POST ${OWN}/consent`]: sharingState({}),
  });
  const { user } = await openApp(PAGE, api);

  expect(await screen.findByText(/The rules have changed/)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Agree to the new rules' }));
  expect(await screen.findByText(SIGN)).toBeInTheDocument();
  expect(api.sent(`POST ${OWN}/consent`)).toEqual([{ policyNumber: DECIDED.number }]);
});

test('another sign-in can only stop', async () => {
  await openApp(PAGE, server({ [`GET ${OWN}`]: sharingState({ isThisDevice: false }) }));

  expect(await screen.findByText(/Sharing was started in another sign-in/)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Stop sharing' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Pause' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Go on sending from this page' })).not.toBeInTheDocument();
});

test('the end of the shift ends the session on the page', async () => {
  const endsAt = new Date(Date.now() - 1000).toISOString();
  let reads = 0;
  await openApp(PAGE, server({
    [`GET ${OWN}`]: () => {
      reads += 1;
      return reads === 1 ? sharingState({ endsAt }) : { ...sharingState(), shifts: [] };
    },
  }));

  await waitFor(() => expect(screen.getByText('No shift of yours runs now')).toBeInTheDocument(), { timeout: 5000 });
});
