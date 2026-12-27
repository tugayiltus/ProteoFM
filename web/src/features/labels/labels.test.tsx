// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem } from '../../../test/fakeApi';
import { drawing, LABEL, LABEL_CODE, NEXT_LABEL } from '../../../test/labels';
import { BUILDING, details, OTHER_SITE, ROOM, SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { SCANNED } from '../../../test/requests';
import type { LocationItem } from '../locations/locations';
import { readLabelCode } from './labels';

const ORG = `/orgs/${NORTH.id}`;
const ASSET = `${ORG}/assets/${BOOSTER.id}`;
const CURRENT = `GET ${ASSET}/labels/current`;
const DRAWING = `GET ${ASSET}/labels/current/svg`;
const CREATE = `POST ${ASSET}/labels`;
const RESOLVE = `GET /labels/${LABEL_CODE}/target`;
const PAGE = `/assets/${BOOSTER.id}/label`;

function server(permissions: ('ViewAssets' | 'ManageLabels')[] = ['ViewAssets', 'ManageLabels']) {
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ASSET}`]: () => BOOSTER,
    [CURRENT]: () => LABEL,
    [DRAWING]: drawing,
    [RESOLVE]: () => ({ kind: 'Asset', id: BOOSTER.id, isActive: true, facilityId: BOOSTER.facilityId }),
  });
}

test.each([
  ['the address of a label', `https://fm.example.test/q/${LABEL_CODE}`, LABEL_CODE],
  ['an address with more behind it', `https://fm.example.test/q/${LABEL_CODE}/?from=print#top`, LABEL_CODE],
  ['a typed code in groups', ' k7m2p 9xq4t ', LABEL_CODE],
  ['a typed code with a hyphen', 'K7M2P-9XQ4T', LABEL_CODE],
  ['another address', 'https://evil.example/assets/K7M2P9XQ4T', null],
  ['an address with a wrong code', 'https://fm.example.test/q/../admin', null],
  ['a letter that no label has', 'K7M2P9XQ4O', null],
  ['a script', 'javascript:alert(1)', null],
  ['nothing', '', null],
])('%s is read as a code or refused', (_, text, code) => {
  expect(readLabelCode(text)).toBe(code);
});

test('the label is shown with its code and printed', async () => {
  const print = vi.fn();
  vi.stubGlobal('print', print);
  const { user } = await openApp(PAGE, server());

  expect(await screen.findByRole('img', { name: 'Label of Booster pump' })).toHaveAttribute('src', expect.stringMatching(/^data:image\/svg\+xml,/));
  expect(screen.getByText('K7M2P 9XQ4T')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Print' }));
  expect(print).toHaveBeenCalledOnce();
});

test('an asset without a label gets its first one without a question', async () => {
  let label: typeof LABEL | undefined;
  const api = server().on({ [CURRENT]: () => label, [CREATE]: () => (label = LABEL) });
  const { user } = await openApp(PAGE, api);

  expect(await screen.findByText('This asset has no label.')).toBeInTheDocument();
  expect(api.asked(DRAWING)).toHaveLength(0);
  await user.click(screen.getByRole('button', { name: 'Create a label' }));

  expect(await screen.findByText('K7M2P 9XQ4T')).toBeInTheDocument();
});

test('a new label replaces the old one only after a question', async () => {
  let label = LABEL;
  const api = server().on({ [CURRENT]: () => label, [CREATE]: () => (label = NEXT_LABEL) });
  const { user } = await openApp(PAGE, api);

  await user.click(await screen.findByRole('button', { name: 'New label' }));
  const dialog = await screen.findByRole('alertdialog');
  expect(api.sent(CREATE)).toHaveLength(0);
  await user.click(within(dialog).getByRole('button', { name: 'New label' }));

  expect(await screen.findByText('B4C5D 6E7F8')).toBeInTheDocument();
  expect(screen.queryByText('K7M2P 9XQ4T')).toBeNull();
});

test('a lost label is revoked after a question', async () => {
  let label: typeof LABEL | undefined = LABEL;
  const revoke = `POST ${ORG}/labels/${LABEL.id}/revoke`;
  const api = server().on({
    [CURRENT]: () => label,
    [revoke]: () => {
      label = undefined;
      return { ...LABEL, revokedAt: '2026-12-02T08:00:00Z' };
    },
  });
  const { user } = await openApp(PAGE, api);

  await user.click(await screen.findByRole('button', { name: 'Revoke the label' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Revoke the label' }));

  expect(await screen.findByText('This asset has no label.')).toBeInTheDocument();
  expect(api.sent(revoke)).toHaveLength(1);
});

test('a technician prints the label and changes nothing', async () => {
  await openApp(PAGE, server(['ViewAssets']));

  expect(await screen.findByRole('button', { name: 'Print' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /label/i })).toBeNull();
});

test('the address of a label leads to its asset, and going back does not return to it', async () => {
  const { address, router } = await openApp('/scan', server());
  await screen.findByRole('heading', { level: 1, name: 'Scan a label' });

  await router.navigate(`/q/${LABEL_CODE}`);
  await waitFor(() => expect(address()).toBe(`/assets/${BOOSTER.id}`));
  await router.navigate(-1);
  await waitFor(() => expect(address()).toBe('/scan'));
});

test('the scan of a label leads to the history of the asset and to new work', async () => {
  const permissions = (['ViewAssets', 'ManageWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null }));
  await openApp(`/q/${LABEL_CODE}`, server().on({ 'GET /me': account({ permissions }) }));

  expect(await screen.findByRole('tab', { name: 'History' })).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'New work order' })).toHaveAttribute('href', `/work-orders/new?asset=${BOOSTER.id}`);
});

test.each([
  [409, 'label.revoked', 'This label is no longer valid. Ask for a new one.'],
  [404, 'not_found', 'This item does not exist any more.'],
])('a label that leads nowhere is explained (%s)', async (status, code, text) => {
  await openApp(`/q/${LABEL_CODE}`, server().on({ [RESOLVE]: () => problem(status, code) }));

  expect(await screen.findByText(text)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Scan another label' })).toHaveAttribute('href', '/scan');
});

test('without a camera the code is typed', async () => {
  const { user, address } = await openApp('/scan', server());

  await user.click(await screen.findByRole('button', { name: 'Start the camera' }));
  expect(await screen.findByText(/^The camera cannot be used/)).toBeInTheDocument();

  const field = screen.getByLabelText(/^Code of the label/);
  await user.type(field, 'k7m2p{Enter}');
  expect(await screen.findByText(/^This is not the code of a label/)).toBeInTheDocument();
  expect(address()).toBe('/scan');
  await user.type(field, ' 9xq4t{Enter}');
  await waitFor(() => expect(address()).toBe(`/assets/${BOOSTER.id}`));
});

test('the list of assets leads to the camera', async () => {
  await openApp('/assets', server().on({ [`GET ${ORG}/assets`]: () => ({ items: [], total: 0 }), [`GET ${ORG}/asset-categories`]: () => ({ items: [], total: 0 }) }));
  await screen.findByRole('heading', { name: 'Assets' });
  expect(within(screen.getByRole('main')).getByRole('link', { name: 'Scan a label' })).toHaveAttribute('href', '/scan');
});

/** A location with its label, for a person with these rights. */
function locationServer(place: LocationItem, permissions: ('ViewLocations' | 'ManageLabels')[] = ['ViewLocations', 'ManageLabels']) {
  const route = `${ORG}/locations/${place.id}`;
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${route}`]: () => details(place),
    [`GET ${route}/labels/current`]: () => LABEL,
    [`GET ${route}/labels/current/svg`]: drawing,
    [RESOLVE]: () => ({ kind: 'Location', id: place.id, isActive: place.isActive, facilityId: place.facilityId }),
  });
}

test('a location gets a label, a new one and none, each after its question', async () => {
  let label: typeof LABEL | undefined;
  const route = `${ORG}/locations/${BUILDING.id}`;
  const create = `POST ${route}/labels`;
  const revoke = `POST ${ORG}/labels/${NEXT_LABEL.id}/revoke`;
  const api = locationServer(BUILDING).on({
    [`GET ${route}/labels/current`]: () => label,
    [create]: () => (label = label ? NEXT_LABEL : LABEL),
    [revoke]: () => {
      label = undefined;
      return { ...NEXT_LABEL, revokedAt: '2026-12-02T08:00:00Z' };
    },
  });
  const { user } = await openApp(`/locations/${BUILDING.id}/label`, api);
  const confirm = async (name: string) => {
    await user.click(await screen.findByRole('button', { name }));
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name }));
  };

  expect(await screen.findByText('This location has no label.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Back to the location' })).toHaveAttribute('href', `/locations/${BUILDING.id}`);
  await user.click(screen.getByRole('button', { name: 'Create a label' }));
  expect(await screen.findByRole('img', { name: `Label of ${BUILDING.name}` })).toBeInTheDocument();
  expect(screen.getByText('K7M2P 9XQ4T')).toBeInTheDocument();

  await confirm('New label');
  expect(await screen.findByText('B4C5D 6E7F8')).toBeInTheDocument();
  await confirm('Revoke the label');
  expect(await screen.findByText('This location has no label.')).toBeInTheDocument();
  expect(api.sent(create)).toHaveLength(2);
  expect(api.sent(revoke)).toHaveLength(1);
});

test('a person without the right to manage labels only prints the one of a location', async () => {
  await openApp(`/locations/${BUILDING.id}/label`, locationServer(BUILDING, ['ViewLocations']));

  expect(await screen.findByRole('button', { name: 'Print' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /label/i })).toBeNull();
});

test('an inactive location keeps its label, but gets no new one', async () => {
  const { unmount } = await openApp(`/locations/${ROOM.id}/label`, locationServer(ROOM));
  expect(await screen.findByText(/^This location is inactive/)).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Revoke the label' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'New label' })).toBeNull();
  unmount();

  await openApp(`/locations/${ROOM.id}/label`, locationServer(ROOM).on({ [`GET ${ORG}/locations/${ROOM.id}/labels/current`]: () => undefined }));
  expect(await screen.findByText('This location has no label.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Create a label' })).toBeNull();
});

test('the address of a label leads to its location, and the typed code to the same page', async () => {
  const { address, router, user } = await openApp(`/q/${LABEL_CODE}`, locationServer(BUILDING));
  await waitFor(() => expect(address()).toBe(`/locations/${BUILDING.id}`));

  await router.navigate('/scan');
  await user.type(await screen.findByLabelText(/^Code of the label/), 'k7m2p 9xq4t{Enter}');
  await waitFor(() => expect(address()).toBe(`/locations/${BUILDING.id}`));
});

test('the label of a location that cannot be read leads back to the locations', async () => {
  const api = locationServer(BUILDING).on({ [`GET ${ORG}/locations/${BUILDING.id}`]: () => problem(404, 'not_found') });
  await openApp(`/locations/${BUILDING.id}/label`, api);

  expect(await screen.findByText('This item does not exist any more.')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1, name: 'Locations' })).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'All locations' })).toHaveAttribute('href', '/locations');
});

test.each([
  ['Asset', 'the own site', SITE.id, `/assets/${BOOSTER.id}`],
  ['Asset', 'the other site', OTHER_SITE.id, `/portal/requests/new?asset=${BOOSTER.id}`],
  ['Location', 'the own site', SITE.id, `/locations/${BUILDING.id}`],
  ['Location', 'the other site', OTHER_SITE.id, `/portal/requests/new?location=${BUILDING.id}`],
])('the right in the site of the label decides which page opens (%s in %s)', async (kind, _, facilityId, page) => {
  const isAsset = kind === 'Asset';
  const { address } = await openApp(`/q/${LABEL_CODE}`, locationServer(BUILDING).on({
    'GET /me': account({
      permissions: [
        { permission: 'ViewAssets', facilityIds: [SITE.id] },
        { permission: 'ViewLocations', facilityIds: [SITE.id] },
        { permission: 'ViewAssetNames', facilityIds: [SITE.id, OTHER_SITE.id] },
        { permission: 'CreateRequests', facilityIds: [OTHER_SITE.id] },
      ],
    }),
    [`GET ${ASSET}`]: () => BOOSTER,
    [`GET ${ORG}/requests/assets/${BOOSTER.id}`]: () => SCANNED,
    [`GET ${ORG}/requests/locations/${BUILDING.id}`]: () => ({ id: BUILDING.id, facilityId, kind: 'Building', path: ['West site', 'Laboratory'] }),
    [`GET ${ORG}/request-categories`]: () => ({ items: [], total: 0 }),
    [RESOLVE]: () => ({ kind, id: isAsset ? BOOSTER.id : BUILDING.id, isActive: true, facilityId }),
  }));

  await waitFor(() => expect(address()).toBe(page));
});
