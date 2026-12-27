// @vitest-environment jsdom
import { act, screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH } from '../../../test/people';
import { FAILED_STEP, REVIEW, WAITING_TITLE } from '../../../test/translations';
import { ApiError } from '../../api/client';

const ADDRESS = '/settings/translations?tab=review';
const approvalOf = ({ translationId }: { translationId: string | null }) => `POST /orgs/${NORTH.id}/translations/${translationId}/approve`;
const APPROVE = approvalOf(WAITING_TITLE);
const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': administrator(), [`GET ${REVIEW}`]: () => [WAITING_TITLE, FAILED_STEP], ...more,
});
const lost = () => {
  throw new TypeError('The connection is lost');
};
const title = () => screen.getByRole('textbox', { name: /^Title/ });
const reload = () => within(screen.getByRole('main')).getByRole('button', { name: 'Load the current version' });

test('the original stands beside its translation, and both name their language', async () => {
  const { user } = await openApp(ADDRESS, server());
  expect(await screen.findByText('Waits for an approval')).toBeInTheDocument();
  expect(screen.getByText('Pump leaks')).toHaveAttribute('lang', 'en');

  await user.click(screen.getByRole('button', { name: 'Check: Pump leaks' }));

  expect(screen.getByRole('heading', { name: 'Work, translation: Deutsch' })).toHaveFocus();
  expect(screen.getByText('Title, original (English)')).toBeInTheDocument();
  expect(screen.getByText('Pump P-101 leaks 5 l per hour.')).toHaveAttribute('lang', 'en');
  expect(title()).toHaveValue('Pumpe leckt');
  expect(title()).toHaveAttribute('lang', 'de');
  expect(screen.getByRole('button', { name: /^Check: Which valve/ })).toHaveAttribute('aria-disabled', 'true');
});

test('a translation is approved as it is, and it leaves the list', async () => {
  let waiting = [WAITING_TITLE];
  const api = server({
    [`GET ${REVIEW}`]: () => waiting,
    [APPROVE]: () => {
      waiting = [];
      return { ...WAITING_TITLE, state: 'Reviewed' };
    },
  });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.click(screen.getByRole('button', { name: 'Approve' }));

  expect(await screen.findByText('The translation is approved.')).toBeInTheDocument();
  expect(api.sent(APPROVE)).toEqual([{ version: 2, sourceVersion: 'a1', texts: null }]);
  expect(await screen.findByRole('heading', { name: 'Nothing waits for an approval' })).toBeInTheDocument();
});

test('a corrected text is approved with all fields', async () => {
  const api = server({ [APPROVE]: () => ({ ...WAITING_TITLE, state: 'Reviewed' }) });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.clear(title());
  await user.type(title(), 'Pumpe undicht');
  await user.click(screen.getByRole('button', { name: 'Approve' }));

  await screen.findByText('The translation is approved.');
  expect(api.sent(APPROVE)).toEqual([{
    version: 2, sourceVersion: 'a1', texts: { title: 'Pumpe undicht', description: 'Pumpe P-101 verliert 5 l pro Stunde.' },
  }]);
});

test('a changed number is refused beside the corrected field only', async () => {
  const { user } = await openApp(ADDRESS, server({ [APPROVE]: () => problem(409, 'translation.changed_terms') }));
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  const description = screen.getByRole('textbox', { name: /^Description/ });
  await user.clear(description);
  await user.type(description, 'Pumpe P-101 verliert 6 l pro Stunde.');
  await user.click(screen.getByRole('button', { name: 'Approve' }));

  await waitFor(() => expect(description).toBeInvalid());
  expect(description).toHaveFocus();
  expect(description).toHaveValue('Pumpe P-101 verliert 6 l pro Stunde.');
  expect(title()).toBeValid();
});

test('a person writes the translation that the server could not make, and no field stays empty', async () => {
  const approve = approvalOf(FAILED_STEP);
  const api = server({ [approve]: () => ({ ...FAILED_STEP, state: 'Reviewed' }) });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Which valve is closed?' }));
  expect(screen.getByText('Write the translation yourself. It is approved with it.')).toBeInTheDocument();
  await user.type(screen.getByRole('textbox', { name: /^Question/ }), 'Hangi vana kapalı?');
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  const option = screen.getByRole('textbox', { name: /^Option 1/ });
  await waitFor(() => expect(option).toBeInvalid());
  expect(api.sent(approve)).toEqual([]);

  await user.type(option, 'Vana V-1');
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  await screen.findByText('The translation is approved.');
  expect(api.sent(approve)).toEqual([{
    version: 3, sourceVersion: 'b1', texts: { label: 'Hangi vana kapalı?', 'option.1': 'Vana V-1' },
  }]);
});

test('after a change of the original only the typed text stays', async () => {
  const api = server({ [APPROVE]: () => problem(409, 'translation.source_changed') });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.type(title(), ' stark');
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(reload()).toBeInTheDocument());

  api.on({ [`GET ${REVIEW}`]: () => [FAILED_STEP] });
  await user.click(reload());

  await expectAlert('This translation does not wait any more.');
  expect(title()).toHaveValue('Pumpe leckt stark');
  expect(title()).toHaveAttribute('readonly');
  expect(screen.queryByRole('textbox', { name: /^Description/ })).toBeNull();
  expect(screen.queryByText('Pump P-101 leaks 5 l per hour.')).toBeNull();
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull();
});

test('the same approval is sent again after a lost connection, and the typed text stays', async () => {
  let isOnline = false;
  const api = server({ [APPROVE]: () => (isOnline ? { ...WAITING_TITLE, state: 'Reviewed' } : lost()) });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.type(title(), ' stark');
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  await screen.findByText(/^It is not certain that this was saved/);
  expect(title()).toHaveValue('Pumpe leckt stark');

  isOnline = true;
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  await screen.findByText('The translation is approved.');
  const keys = api.calls.filter(({ route }) => route === APPROVE).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(new Set(keys).size).toBe(1);
});

test('without the right to approve no translation stays on the screen', async () => {
  const api = server({ [APPROVE]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.click(screen.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(reload()).toBeInTheDocument());

  api.on({ [`GET ${REVIEW}`]: () => problem(403, 'auth.forbidden') });
  await user.click(reload());

  await waitFor(() => expect(screen.queryByText('Pump leaks')).toBeNull());
  expect(screen.queryByRole('textbox')).toBeNull();
  expect(screen.queryByRole('table')).toBeNull();
});

test('while the connection is lost the list goes, and the open form keeps the typed text', async () => {
  const api = server({ [APPROVE]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Check: Pump leaks' }));
  await user.type(title(), ' stark');

  api.on({
    [`GET ${REVIEW}`]: () => {
      throw new ApiError(0, 'network');
    },
  });
  act(() => {
    window.dispatchEvent(new Event('visibilitychange'));
  });

  await waitFor(() => expect(screen.queryByRole('table')).toBeNull(), { timeout: 5000 });
  await expectAlert('There is no connection to the server.');
  expect(title()).toHaveValue('Pumpe leckt stark');
  expect(screen.getByRole('button', { name: 'Approve' })).toBeInTheDocument();
});
