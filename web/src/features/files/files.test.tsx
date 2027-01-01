// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem } from '../../../test/fakeApi';
import { chosenFile, FILES, MANUAL, PHOTO } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { pauseWhileChecked } from './files';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `${ORG}/assets/${BOOSTER.id}/files`;
const PAGE = `/assets/${BOOSTER.id}?tab=files`;

function server(permissions: ('ViewAssets' | 'ManageAssets')[] = ['ViewAssets', 'ManageAssets']) {
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
    [`GET ${LIST}`]: () => ({ items: FILES, total: FILES.length }),
  });
}

const picker = () => screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' });

test('the files of an asset are shown with a preview, their size and the person who added them', async () => {
  await openApp(PAGE, server());

  const photo = await rowOf(PHOTO.name);
  expect(photo.getByRole('link', { name: PHOTO.name })).toHaveAttribute('href', `/api/v1${ORG}/files/${PHOTO.id}/content`);
  expect(photo.getByText('2.4 MB')).toBeInTheDocument();
  expect(photo.getByText('Ada Yılmaz')).toBeInTheDocument();
  expect(photo.getByRole('presentation')).toHaveAttribute('src', `/api/v1${ORG}/files/${PHOTO.id}/thumbnail`);
  const manual = await rowOf(MANUAL.name);
  expect(manual.getByText('81 kB')).toBeInTheDocument();
  expect(manual.queryByRole('presentation')).toBeNull();
});

test.each([
  ['Waiting', /^Being checked/],
  ['Refused', /^Closed, because something harmful/],
  ['Failed', /^It cannot be checked now/],
  ['Uncheckable', /^Closed, because it cannot be checked/],
] as const)('a file in the state %s says why it is closed and offers no download', async (scanState, text) => {
  const api = server().on({ [`GET ${LIST}`]: () => ({ items: [{ ...PHOTO, scanState }], total: 1 }) });
  await openApp(PAGE, api);

  const photo = await rowOf(PHOTO.name);
  expect(photo.getByText(text)).toBeInTheDocument();
  expect(photo.queryByRole('link')).toBeNull();
  expect(photo.queryByRole('presentation')).toBeNull();
  expect(photo.getByRole('button', { name: 'Delete pump.jpg' })).toBeInTheDocument();
});

test('a file opens on the page as soon as its check has ended', async () => {
  let scanState: 'Waiting' | 'Clean' = 'Waiting';
  await openApp(PAGE, server().on({ [`GET ${LIST}`]: () => ({ items: [{ ...PHOTO, scanState }], total: 1 }) }));
  expect((await rowOf(PHOTO.name)).queryByRole('link')).toBeNull();

  scanState = 'Clean';

  expect(await screen.findByRole('link', { name: PHOTO.name }, { timeout: 8000 })).toBeInTheDocument();
}, 15_000);

test('only a check without an end is waited for', () => {
  expect(pauseWhileChecked(['Clean', 'Waiting'])).toBeGreaterThan(0);
  expect(pauseWhileChecked(['Failed'])).toBeGreaterThan(0);
  expect(pauseWhileChecked(['Clean', 'Refused', 'Uncheckable', null])).toBe(false);
  expect(pauseWhileChecked()).toBe(false);
});

test('a photo is sent unchanged with its name and type, and the list is read again', async () => {
  const api = server().on({ [`POST ${LIST}`]: () => PHOTO });
  const { user } = await openApp(PAGE, api);

  await user.upload(await picker(), chosenFile('boiler room.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));

  expect(await screen.findByText('The file is saved.')).toBeInTheDocument();
  expect(api.sent(`POST ${LIST}`)).toEqual([{ type: 'image/jpeg', text: 'pixels' }]);
  expect(api.asked(`POST ${LIST}`)).toEqual(['name=boiler%20room.jpg']);
  await waitFor(() => expect(api.asked(`GET ${LIST}`)).toHaveLength(2));
});

test('a refused file is explained and stays chosen', async () => {
  const api = server().on({ [`POST ${LIST}`]: () => problem(503, 'storage.unavailable') });
  const { user } = await openApp(PAGE, api);

  await user.upload(await picker(), chosenFile('boiler.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));

  expect(await screen.findByText(/^Files are not available at the moment/)).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Upload' })).not.toHaveAttribute('aria-disabled', 'true'));
  expect(screen.getByText('boiler.jpg')).toBeInTheDocument();
});

test('a file is deleted only after a question', async () => {
  const route = `DELETE ${ORG}/files/${MANUAL.id}`;
  const api = server().on({ [route]: () => undefined });
  const { user } = await openApp(PAGE, api);

  await user.click((await rowOf(MANUAL.name)).getByRole('button', { name: 'Delete manual.pdf' }));
  const dialog = await screen.findByRole('alertdialog');
  expect(api.sent(route)).toHaveLength(0);
  await user.click(within(dialog).getByRole('button', { name: 'Delete manual.pdf' }));

  await waitFor(() => expect(api.sent(route)).toHaveLength(1));
  await waitFor(() => expect(api.asked(`GET ${LIST}`)).toHaveLength(2));
});

test('after the last file is deleted, the focus goes to the title', async () => {
  let items = [MANUAL];
  const api = server().on({
    [`GET ${LIST}`]: () => ({ items, total: items.length }),
    [`DELETE ${ORG}/files/${MANUAL.id}`]: () => {
      items = [];
      return undefined;
    },
  });
  const { user } = await openApp(PAGE, api);
  const name = 'Delete manual.pdf';
  await user.click((await rowOf(MANUAL.name)).getByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name }));
  await waitFor(() => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a technician sees the files and changes none', async () => {
  await openApp(PAGE, server(['ViewAssets']));

  await rowOf(PHOTO.name);
  expect(screen.queryByRole('button', { name: /^(Upload|Delete)/ })).toBeNull();
});
