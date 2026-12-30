// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator } from '../../../test/people';
import { onSharing, OWN, OWN_SESSION, SHARING_LOOK, SHARING_POINT, SHARING_SESSION } from '../../../test/sharing';

const PAGE = '/profile/location-sharing';
const SESSIONS = 'Your sharing so far';
const LOOKS = 'Who looked at your position';
const POINTS = `GET ${OWN}/sessions/${SHARING_SESSION.id}/points`;
const SHOW = /^Show positions: /;
const SHOWN = '41.01230, 29.04560';

const server = (more: Record<string, Handler | Reply> = {}) => onSharing(new FakeApi({ 'GET /me': administrator() }), more);

test('the person sees when and why the sharing ended', async () => {
  await openApp(PAGE, server({
    [`GET ${OWN}/sessions`]: { items: [SHARING_SESSION, { ...SHARING_SESSION, id: OWN_SESSION.id, endedAt: null, endReason: null, pointCount: 0 }], total: 2 },
  }));

  const table = within(await screen.findByRole('table', { name: SESSIONS }));
  expect(table.getByText('The shift was over')).toBeInTheDocument();
  expect(table.getByText('Still runs')).toBeInTheDocument();
  expect(table.getByText('1 position')).toBeInTheDocument();
  // Without a kept position there is nothing to open.
  expect(table.getAllByRole('button', { name: SHOW })).toHaveLength(1);
});

test('the own track names time, accuracy and the end of the keeping, without a map', async () => {
  const api = server({
    [POINTS]: { items: [{ ...SHARING_POINT, isOld: true, isInaccurate: true, accuracyMeters: 240.2 }], total: 1 },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: SHOW }));

  const dialog = within(await screen.findByRole('dialog', { name: 'Positions' }));
  expect(await dialog.findByText(SHOWN)).toBeInTheDocument();
  expect(dialog.getByText('Accurate to about 241 m')).toBeInTheDocument();
  expect(dialog.getByText('Inaccurate')).toBeInTheDocument();
  expect(dialog.getByText('Arrived late')).toBeInTheDocument();
  expect(dialog.getByRole('columnheader', { name: 'Kept until' })).toBeInTheDocument();
  expect(dialog.queryByRole('link')).not.toBeInTheDocument();

  await user.click(dialog.getByRole('button', { name: 'Close' }));
  await waitFor(() => expect(screen.queryByText(SHOWN)).not.toBeInTheDocument());
});

test('no track is read before the person opens it', async () => {
  const api = server();
  await openApp(PAGE, api);
  await screen.findByRole('button', { name: SHOW });

  expect(api.asked(POINTS)).toEqual([]);
});

test('the person sees who looked, and how often', async () => {
  await openApp(PAGE, server());

  const table = within(await screen.findByRole('table', { name: LOOKS }));
  expect(table.getByText(SHARING_LOOK.viewer.name)).toBeInTheDocument();
  expect(table.getByText('3 times')).toBeInTheDocument();
});

test('empty lists say so', async () => {
  const nothing = { items: [], total: 0 };
  await openApp(PAGE, server({ [`GET ${OWN}/sessions`]: nothing, [`GET ${OWN}/looks`]: nothing }));

  expect(await screen.findByText('You have not shared anything yet')).toBeInTheDocument();
  expect(await screen.findByText('Nobody has looked at your position')).toBeInTheDocument();
});

test('a list that cannot be read leaves the button to share usable', async () => {
  await openApp(PAGE, server({ [`GET ${OWN}/looks`]: () => problem(400, 'request.invalid') }));

  expect(await screen.findByRole('button', { name: 'Agree and start' })).toBeInTheDocument();
  expect(await screen.findByRole('heading', { name: LOOKS })).toBeInTheDocument();
  expect(screen.queryByText('Nobody has looked at your position')).not.toBeInTheDocument();
});
