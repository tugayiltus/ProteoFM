// @vitest-environment jsdom
import { fireEvent, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem } from '../../../test/fakeApi';
import { CLIP, MANUAL, PHOTO } from '../../../test/files';
import { BORA } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { FORM, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import type { components } from '../../api/schema';

type Definition = components['schemas']['ProcedureDefinition'];

const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const CONTENT = `/orgs/${NORTH.id}/files`;
const VIDEO = `GET ${CONTENT}/${CLIP.id}/content`;
const LOAD = /^Load the video bleeding.mp4/;
const ADDRESS = 'blob:video';

const CONTENTS: Definition = { sections: [...FORM.sections, { id: 'more', title: 'More', fields: [
  { type: 'picture', id: 'picture', phase: 'Work', label: 'The seal from below', fileId: PHOTO.id },
  {
    type: 'text', id: 'text', phase: 'Work', label: 'Remarks', note: 'Close the valve first.', webAddress: 'https://north.test/pumps',
    documentId: MANUAL.id, videoId: CLIP.id, responsibleId: BORA.id, assetId: BOOSTER.id,
  },
  { type: 'text', id: 'other', phase: 'Work', label: 'Other remarks', responsibleRole: 'Technician', documentId: 'gone' },
] }] };

const create = vi.fn<(blob: Blob) => string>(() => ADDRESS);
const revoke = vi.fn<(address: string) => void>();

beforeEach(() => {
  // jsdom can give no file an address.
  Object.assign(URL, { createObjectURL: create, revokeObjectURL: revoke });
});

afterEach(() => {
  vi.clearAllMocks();
});

async function openPreview(more = '', routes: ConstructorParameters<typeof FakeApi>[0] = {}, files = [PHOTO, MANUAL, CLIP]) {
  const library = procedureServer({ definition: CONTENTS, files });
  const server = new FakeApi({
    'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
    ...library.routes,
    [`GET /orgs/${NORTH.id}/members`]: { items: [BORA], total: 1 },
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: BOOSTER,
    [VIDEO]: () => new Response('moving images', { headers: { 'Content-Type': 'video/mp4' } }),
    ...routes,
  });
  const app = await openApp(`/procedures/${PUMP_ROUND.id}/preview${more}`, server);
  await screen.findByRole('group', { name: 'During the work' });
  return { ...app, library, server };
}

test('the preview shows the contents of the steps', async () => {
  await openPreview();
  expect(await screen.findByRole('img', { name: 'The seal from below' })).toHaveAttribute('src', `/api/v1${CONTENT}/${PHOTO.id}/content`);
  expect(screen.getByText('Close the valve first.')).toBeInTheDocument();
  const link = screen.getByRole('link', { name: /^https:\/\/north\.test\/pumps/ });
  expect(link).toHaveAttribute('href', 'https://north.test/pumps');
  expect(link).toHaveAttribute('target', '_blank');
  expect(link.getAttribute('rel')).toContain('noopener');
  expect(screen.getByText('Opens another website, outside this application.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'manual.pdf' })).toBeInTheDocument();
  expect(await screen.findByText('Responsible: Bora Kaya')).toBeInTheDocument();
  expect(screen.getByText('Responsible: Technician')).toBeInTheDocument();
  expect(await screen.findByText('Asset: Booster pump (P-1)')).toBeInTheDocument();
  expect(screen.getByText('The file is no longer there')).toBeInTheDocument();
});

test('a published version shows its own files', async () => {
  const contents = { number: 1, title: 'First pump round', description: '', publishedAt: '2026-11-01T08:00:00Z', definition: CONTENTS, files: [PHOTO, MANUAL, CLIP] };
  const states = CONTENTS.sections.flatMap(({ fields }) => fields).map(({ id, phase }) => (
    { fieldId: id, phase, isVisible: true, isRequired: false, fault: null, isOutsideExpected: false }
  ));
  const { server } = await openPreview('?version=1', {
    [`GET ${ONE}/versions/1`]: contents,
    [`POST ${ONE}/versions/1/preview`]: { fields: states, unknownFieldIds: [] },
  });
  expect(await screen.findByRole('img', { name: 'The seal from below' })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: LOAD })).toBeInTheDocument();
  expect(server.asked(`GET ${ONE}/files`)).toEqual([]);
});

test('a file that is not checked is not shown', async () => {
  await openPreview('', {}, [{ ...PHOTO, scanState: 'Waiting' }, MANUAL, { ...CLIP, scanState: 'Refused' }]);
  expect(await screen.findByText('pump.jpg')).toBeInTheDocument();
  expect(screen.queryByRole('img', { name: 'The seal from below' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: LOAD })).not.toBeInTheDocument();
});

test('a video is read only on request, does not start by itself, and is released at the end', async () => {
  const { user, server, unmount } = await openPreview();
  const load = await screen.findByRole('button', { name: LOAD });
  expect(server.asked(VIDEO)).toEqual([]);
  await user.click(load);
  const player = await screen.findByLabelText<HTMLVideoElement>('bleeding.mp4');
  expect(player).toHaveAttribute('src', ADDRESS);
  expect(player.controls).toBe(true);
  expect(player.autoplay).toBe(false);
  expect(player).toHaveFocus();
  const [blob] = create.mock.calls[0] ?? [];
  expect(blob?.type).toBe('video/mp4');
  expect(blob?.size).toBe('moving images'.length);
  expect(revoke).not.toHaveBeenCalled();
  unmount();
  expect(revoke).toHaveBeenCalledWith(ADDRESS);
});

test('a video that the browser cannot play says so', async () => {
  const { user } = await openPreview();
  await user.click(await screen.findByRole('button', { name: LOAD }));
  fireEvent.error(await screen.findByLabelText('bleeding.mp4'));
  expect(await screen.findByText('This browser cannot play the video.')).toHaveAttribute('role', 'alert');
});

test('another video of the same step does not keep the player of the one before', async () => {
  const next = { ...CLIP, id: `${CLIP.id.slice(0, -1)}9`, name: 'filling.mp4' };
  const { user, library } = await openPreview('', {}, [PHOTO, MANUAL, CLIP, next]);
  await user.click(await screen.findByRole('button', { name: LOAD }));
  await screen.findByLabelText('bleeding.mp4');
  library.saveElsewhere({ sections: CONTENTS.sections.map((section) => ({
    ...section, fields: section.fields.map((field) => (field.id === 'text' ? { ...field, videoId: next.id } : field)),
  })) });
  window.dispatchEvent(new Event('visibilitychange'));
  expect(await screen.findByRole('button', { name: /^Load the video filling.mp4/ })).toBeInTheDocument();
  expect(screen.queryByLabelText('filling.mp4')).not.toBeInTheDocument();
  expect(revoke).toHaveBeenCalledWith(ADDRESS);
});

test('loading a video shows its progress and can be stopped', async () => {
  let letGo = () => {};
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const { user } = await openPreview('', { [VIDEO]: async () => {
    await gate;
    return new Response('moving images');
  } });
  await user.click(await screen.findByRole('button', { name: LOAD }));
  expect(await screen.findByRole('progressbar', { name: 'The video is being loaded' })).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  letGo();
  expect(await screen.findByRole('button', { name: LOAD })).toBeInTheDocument();
  expect(screen.queryByLabelText('bleeding.mp4')).not.toBeInTheDocument();
  expect(create).not.toHaveBeenCalled();
});

test('a video that does not arrive explains it and can be asked for again', async () => {
  const { user, server } = await openPreview('', { [VIDEO]: () => problem(404, 'not_found') });
  await user.click(await screen.findByRole('button', { name: LOAD }));
  expect(await screen.findByText('This item does not exist any more.')).toBeInTheDocument();
  server.on({ [VIDEO]: () => new Response('moving images') });
  await user.click(screen.getByRole('button', { name: LOAD }));
  await waitFor(() => expect(screen.getByLabelText('bleeding.mp4')).toBeInTheDocument());
});
