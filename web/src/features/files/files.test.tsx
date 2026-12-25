// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem } from '../../../test/fakeApi';
import { chosenFile, FILES, MANUAL, PHOTO } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';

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
  expect(screen.getByRole('button', { name: 'Upload' })).toBeEnabled();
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

test('a technician sees the files and changes none', async () => {
  await openApp(PAGE, server(['ViewAssets']));

  await rowOf(PHOTO.name);
  expect(screen.queryByRole('button', { name: /^(Upload|Delete)/ })).toBeNull();
});
