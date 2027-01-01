// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator } from '../../../test/people';
import { DECIDED, onSharing, POLICY, TERMS, UNDECIDED } from '../../../test/sharing';

const PAGE = '/admin/location-sharing';
const OFF = 'Live positions are off';
const ON = 'Live positions are on';

const server = (more: Record<string, Handler | Reply> = {}) => onSharing(new FakeApi({ 'GET /me': administrator() }), more);

test('without a decision the page says that nothing is collected, and suggests nothing', async () => {
  await openApp(PAGE, server({ [`GET ${POLICY}`]: UNDECIDED }));

  expect(await screen.findByText(OFF)).toBeInTheDocument();
  expect(screen.getByText('Nothing is collected.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /^Purpose/ })).toHaveValue('');
  screen.getAllByRole('radio').forEach((choice) => expect(choice).not.toBeChecked());
  expect(screen.getByRole('spinbutton', { name: /^Seconds between two positions/ })).toHaveValue('');
  expect(screen.queryByRole('button', { name: 'Withdraw' })).not.toBeInTheDocument();
});

test('a decision needs every answer', async () => {
  const api = server({ [`GET ${POLICY}`]: UNDECIDED });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Publish' }));

  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Purpose/ })).toBeInvalid());
  expect(api.sent(`PUT ${POLICY}`)).toEqual([]);
});

test('the first decision is published', async () => {
  let policy = UNDECIDED;
  const api = server({
    [`GET ${POLICY}`]: () => policy,
    [`PUT ${POLICY}`]: () => {
      policy = { ...DECIDED, number: 1 };
      return policy;
    },
  });
  const { user } = await openApp(PAGE, api);
  await user.type(await screen.findByRole('textbox', { name: /^Purpose/ }), TERMS.purpose);
  await user.click(screen.getByRole('radio', { name: 'People with the right at the site of the shift' }));
  await user.type(screen.getByRole('spinbutton', { name: /^Seconds between two positions/ }), '60');
  await user.type(screen.getByRole('spinbutton', { name: /^Hours to keep a position/ }), '24');
  await user.tab();
  await user.click(screen.getByRole('button', { name: 'Publish' }));

  expect(await screen.findByText(ON)).toBeInTheDocument();
  expect(api.sent(`PUT ${POLICY}`)).toEqual([{ number: 0, ...TERMS }]);
  expect(screen.getByText('The new rules count now.')).toBeInTheDocument();
});

test('a refused number stands beside its field', async () => {
  const api = server({ [`PUT ${POLICY}`]: problem(400, 'validation.failed', { errors: { samplingSeconds: ['not_supported'] } }) });
  const { user } = await openApp(PAGE, api);
  const seconds = await screen.findByRole('spinbutton', { name: /^Seconds between two positions/ });
  await user.clear(seconds);
  await user.type(seconds, '5');
  await user.tab();
  await user.click(screen.getByRole('button', { name: 'Publish' }));

  await waitFor(() => expect(seconds).toBeInvalid());
  expect(api.sent(`PUT ${POLICY}`)).toEqual([{ number: 3, ...TERMS, samplingSeconds: 5 }]);
});

test('a decision of somebody else is not overwritten', async () => {
  let policy = DECIDED;
  const api = server({
    [`GET ${POLICY}`]: () => policy,
    [`PUT ${POLICY}`]: () => {
      policy = { ...DECIDED, number: 4, terms: { ...TERMS, retentionHours: 8 } };
      return problem(409, 'version.conflict');
    },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Publish' }));
  const name = 'Load the current version';
  await user.click(await screen.findByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));

  await waitFor(() => expect(screen.getByRole('spinbutton', { name: /^Hours to keep a position/ })).toHaveValue('8'));
});

test('a decision is withdrawn after a question, and the focus goes to the title', async () => {
  let policy = DECIDED;
  const api = server({
    [`GET ${POLICY}`]: () => policy,
    [`DELETE ${POLICY}`]: () => {
      policy = { number: 4, terms: null, decidedAt: '2027-01-04T08:00:00Z' };
      return policy;
    },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Withdraw' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Withdraw' }));
  expect(question.getByText(/Sharing ends for everybody who shares now/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Withdraw' }));

  expect(await screen.findByText(OFF)).toBeInTheDocument();
  expect(api.asked(`DELETE ${POLICY}`)).toEqual(['number=3']);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('somebody who may not decide sees why', async () => {
  await openApp(PAGE, server({ [`GET ${POLICY}`]: problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});
